using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace NetConfiger.Mcp;
internal sealed class LocalApproval
{
    private static readonly SemaphoreSlim Manual = new(1,1);
    private static readonly object AuditLock = new();
    private readonly string state;
    public LocalApproval():this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenAI-Local-Desktop-MCP")){}
    internal LocalApproval(string isolatedState){state=isolatedState;}
    internal static string Policy(string raw, long now)
    {
        if(raw=="always") return "always";
        if(raw.StartsWith("until:",StringComparison.Ordinal) &&
           long.TryParse(raw.AsSpan(6),System.Globalization.NumberStyles.None,null,out var until) &&
           until>now && until<=now+28800) return "temporary";
        return "ask";
    }
    private string CurrentPolicy()
    {
        try { return Policy(File.ReadAllText(Path.Combine(state,"authorization-mode.txt")).Trim(),DateTimeOffset.UtcNow.ToUnixTimeSeconds()); }
        catch { return "ask"; }
    }
    private void Audit(string id,string tool,string outcome,string mode)
    {
        lock(AuditLock) {
            Directory.CreateDirectory(state);
            File.AppendAllText(Path.Combine(state,"native-audit.jsonl"),JsonSerializer.Serialize(new {time=DateTimeOffset.UtcNow,id,tool,outcome,mode})+"\n",new UTF8Encoding(false));
        }
    }
    internal async Task<T> Run<T>(string tool, object arguments, Func<Task<T>> operation, CancellationToken ct)
    {
        var mode=CurrentPolicy(); var id=Guid.NewGuid().ToString("N");
        if(mode=="ask") {
            if(!await Manual.WaitAsync(0,ct)) { Audit(id,tool,"denied_busy",mode); throw new InvalidOperationException("Another local approval is pending."); }
            try {
                if(!await Confirm(tool,arguments,ct)) { Audit(id,tool,"denied",mode); throw new InvalidOperationException("Local approval denied or timed out."); }
                mode="manual";
            } finally { Manual.Release(); }
        }
        ct.ThrowIfCancellationRequested();
        // Fail closed if authorization cannot be recorded.
        Audit(id,tool,"authorized",mode);
        try { var result=await operation(); Audit(id,tool,"completed",mode); return result; }
        catch { try { Audit(id,tool,"error",mode); } catch {} throw; }
    }
    private static async Task<bool> Confirm(string tool,object args,CancellationToken ct)
    {
        var payload=JsonSerializer.Serialize(new{tool,arguments=args},new JsonSerializerOptions{WriteIndented=true});
        if(payload.Length>65536) return false;
        var prompt=Path.Combine(AppContext.BaseDirectory,"ApprovalPrompt.exe");
        if(!File.Exists(prompt)) return false;
        using var p=new Process{StartInfo=new ProcessStartInfo(prompt){UseShellExecute=false,RedirectStandardInput=true,StandardInputEncoding=new UTF8Encoding(false)}};
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        try {
            if(!p.Start()) return false;
            await p.StandardInput.WriteAsync(payload.AsMemory(),timeout.Token);
            p.StandardInput.Close();
            await p.WaitForExitAsync(timeout.Token);
            return p.ExitCode==0;
        } catch { try { if(!p.HasExited)p.Kill(true); } catch {} return false; }
    }
}
