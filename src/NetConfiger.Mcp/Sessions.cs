using System.Collections.Concurrent;
using System.Diagnostics;

namespace NetConfiger.Mcp;
internal sealed class Sessions : IDisposable
{
    private readonly ConcurrentDictionary<int,Session> sessions=new();
    private readonly object startLock=new();
    private bool disposed;
    private sealed class Session(Process p):IDisposable
    {
        internal readonly Process Process=p;
        internal readonly object Gate=new();
        internal readonly SemaphoreSlim InputGate=new(1,1);
        internal readonly Queue<(long Offset,string Text)> Output=new();
        internal long Next,First; internal int Size;
        internal void Append(string text)
        {
            lock(Gate) {
                Output.Enqueue((Next,text)); Next+=text.Length; Size+=text.Length;
                while(Size>512*1024 && Output.TryDequeue(out var item)){Size-=item.Text.Length;First=item.Offset+item.Text.Length;}
            }
        }
        internal async Task Pump(StreamReader reader,string prefix)
        {
            char[] b=new char[4096];
            try { int n; while((n=await reader.ReadAsync(b))>0)Append(prefix+new string(b,0,n)); }catch{}
        }
        internal object Read(long offset,int max)
        {
            lock(Gate) {
                long requested=Math.Max(offset,First); var sb=new System.Text.StringBuilder();
                foreach(var x in Output) {
                    int skip=(int)Math.Clamp(requested-x.Offset,0,x.Text.Length);
                    int n=Math.Min(x.Text.Length-skip,max-sb.Length);
                    if(n>0)sb.Append(x.Text.AsSpan(skip,n));
                    if(sb.Length>=max)break;
                }
                return new {pid=Process.Id,output=sb.ToString(),nextOffset=requested+sb.Length,earliestOffset=First,truncated=offset<First,exited=Process.HasExited,exitCode=Process.HasExited?(int?)Process.ExitCode:null};
            }
        }
        public void Dispose(){try{if(!Process.HasExited)Process.Kill(true);}catch{} Process.Dispose();}
    }
    private Session Get(int pid)=>sessions.TryGetValue(pid,out var s)?s:throw new ArgumentException("Unknown managed session.");
    internal int Start(string command,string? cwd,string shell)
    {
        lock(startLock){
            ObjectDisposedException.ThrowIf(disposed,this);
            if(sessions.Count>=32)throw new InvalidOperationException("Session limit reached; release completed sessions.");
            var info=new ProcessStartInfo {UseShellExecute=false,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,CreateNoWindow=true,WorkingDirectory=cwd is null?Environment.CurrentDirectory:LocalTools.FullPath(cwd)};
            if(shell=="powershell") {
                info.FileName=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),"WindowsPowerShell","v1.0","powershell.exe");
                info.ArgumentList.Add("-NoProfile");info.ArgumentList.Add("-Command");info.ArgumentList.Add(command);
            } else if(shell=="cmd") {
                info.FileName=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),"cmd.exe");
                info.ArgumentList.Add("/d");info.ArgumentList.Add("/c");info.ArgumentList.Add(command);
            } else throw new ArgumentException("Shell must be powershell or cmd.");
            var p=new Process{StartInfo=info};
            try {
                if(!p.Start())throw new InvalidOperationException("Process did not start.");
                var s=new Session(p);
                if(!sessions.TryAdd(p.Id,s)){s.Dispose();throw new InvalidOperationException("Duplicate process ID.");}
                _=s.Pump(p.StandardOutput,"");_=s.Pump(p.StandardError,"[stderr] ");
                return p.Id;
            } catch {p.Dispose();throw;}
        }
    }
    internal object Read(int pid,long offset,int limit)=>Get(pid).Read(Math.Max(0,offset),Math.Clamp(limit,1,65536));
    internal async Task Input(int pid,string input,CancellationToken ct)
    {
        var s=Get(pid);await s.InputGate.WaitAsync(ct);
        try{await s.Process.StandardInput.WriteLineAsync(input.AsMemory(),ct);await s.Process.StandardInput.FlushAsync(ct);}finally{s.InputGate.Release();}
    }
    internal object List()=>sessions.Values.Select(s=>new {pid=s.Process.Id,exited=s.Process.HasExited,exitCode=s.Process.HasExited?(int?)s.Process.ExitCode:null}).ToArray();
    internal void Stop(int pid){var s=Get(pid);if(!s.Process.HasExited)s.Process.Kill(true);}
    internal void Release(int pid){var s=Get(pid);if(!s.Process.HasExited)throw new InvalidOperationException("Stop session before release.");if(sessions.TryRemove(pid,out var x))x.Dispose();}
    public void Dispose(){lock(startLock){disposed=true;foreach(var s in sessions.Values)s.Dispose();sessions.Clear();}}
}
