using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

internal sealed class SupervisorHost
{
    static readonly string Dir = AppDomain.CurrentDomain.BaseDirectory;
    static readonly string Root = Path.GetDirectoryName(Dir.TrimEnd('\\'));
#if TEST_FIXTURE
    static readonly string State = Path.Combine(Dir,"test-state");
    const string GlobalName=@"Global\NetConfiger-Supervisor-Fixture-v2";
    const string LocalName=@"Local\NetConfiger-Supervisor-Fixture-v2";
    const string StopName=@"Local\NetConfiger-Supervisor-Fixture-Stop-v2";
    const int Port=28789;
#else
    static readonly string State = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenAI-Local-Desktop-MCP");
    const string GlobalName=@"Global\OpenAI-Local-Desktop-MCP-Supervisor-v2";
    const string LocalName=@"Local\OpenAI-Local-Desktop-MCP-Supervisor";
    const string StopName=@"Local\NetConfiger-Desktop-MCP-Stop-v2";
    const int Port=18789;
#endif
    static readonly string Log = Path.Combine(Dir,"supervisor.log");
    static readonly string Status = Path.Combine(Dir,"supervisor-state.txt");
    static EventWaitHandle stop;
    static IntPtr lifetimeJob=IntPtr.Zero;
    static int pid=Process.GetCurrentProcess().Id;
    static long started=Process.GetCurrentProcess().StartTime.ToUniversalTime().Ticks;
    sealed class StartupFailure:Exception { public readonly string Code; public StartupFailure(string c):base(c){Code=c;} }
    static void Note(string text)
    {
        try {
            if(File.Exists(Log)&&new FileInfo(Log).Length>5*1024*1024) {
                string prev=Log+".previous";if(File.Exists(prev))File.Delete(prev);File.Move(Log,prev);
            }
            File.AppendAllText(Log,DateTimeOffset.Now.ToString("o")+" "+text+Environment.NewLine,new UTF8Encoding(false));
        }catch{}
    }
    static void Report(string phase,string code,int tunnelPid)
    {
        string temp=Status+"."+pid+".tmp";
        bool written=false;
        for(int i=0;i<20&&!written;i++){
            try{
                File.WriteAllLines(temp,new[]{phase,code,pid.ToString(),started.ToString(),tunnelPid.ToString(),DateTimeOffset.UtcNow.ToString("o")},new UTF8Encoding(false));
                if(File.Exists(Status))File.Replace(temp,Status,null);else File.Move(temp,Status);
                written=true;
            }catch(IOException){Thread.Sleep(50);}
             catch(UnauthorizedAccessException){Thread.Sleep(50);}
        }
        if(!written)Note("STATE_WRITE_FAILED");
        try{if(File.Exists(temp))File.Delete(temp);}catch{}
        Note(phase+" "+code+" host="+pid+" tunnel="+tunnelPid);
    }
    static bool Occupied()
    {
        foreach(var e in IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners())if(e.Port==Port)return true;
        return false;
    }
    static bool Healthy()
    {
        try{var r=(HttpWebRequest)WebRequest.Create("http://127.0.0.1:"+Port+"/health");r.Proxy=null;r.Timeout=1500;r.ReadWriteTimeout=1500;
            using(var res=r.GetResponse())using(var reader=new StreamReader(res.GetResponseStream())){
                string s=reader.ReadToEnd();return Regex.IsMatch(s,"\"ready\"\\s*:\\s*true")&&Regex.IsMatch(s,"\"live\"\\s*:\\s*true");
            }
        }catch{return false;}
    }
    static Dictionary<string,string> EnvironmentFor(string key,string id,string engine)
    {
        var env=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(DictionaryEntry e in Environment.GetEnvironmentVariables())if(e.Key is string&&e.Value is string)env[(string)e.Key]=(string)e.Value;
        foreach(string k in new[]{"CONTROL_PLANE_API_KEY","CONTROL_PLANE_TUNNEL_ID","OPENAI_API_KEY","TUNNEL_CLIENT_HTTP_PROXY","CONTROL_PLANE_HTTP_PROXY","LOCAL_MCP_SOCKS_URL","LOCAL_MCP_BRIDGE_TOKEN"})env.Remove(k);
        env["CONTROL_PLANE_API_KEY"]=key;env["CONTROL_PLANE_TUNNEL_ID"]=id;env["MCP_COMMAND"]="\""+engine.Replace('\\','/')+"\""; // Upstream command parser treats backslashes as escapes.
        env["HEALTH_LISTEN_ADDR"]="127.0.0.1:"+Port;env["MCP_STDIO_FAILURE_POLICY"]="restart";
        env["LOG_LEVEL"]="info";env["LOG_FILE"]=Path.Combine(Dir,"tunnel.log");
        return env;
    }
    static string Decode(string hex)
    {
        if(hex.Length==0||hex.Length%2!=0||hex.Length>65536||!Regex.IsMatch(hex,@"\A[0-9a-fA-F]+\z"))throw new StartupFailure("CREDENTIAL_INVALID");
        byte[] b=new byte[hex.Length/2];byte[] plain=null;
        try{
            for(int i=0;i<b.Length;i++)b[i]=Convert.ToByte(hex.Substring(i*2,2),16);
            plain=ProtectedData.Unprotect(b,null,DataProtectionScope.CurrentUser);
            string key=Encoding.Unicode.GetString(plain);
            if(String.IsNullOrWhiteSpace(key)||key.IndexOfAny(new[]{'\r','\n','\0'})>=0)throw new StartupFailure("CREDENTIAL_INVALID");
            return key;
        }catch(CryptographicException){throw new StartupFailure("CREDENTIAL_DECRYPT_FAILED");}
        finally{Array.Clear(b,0,b.Length);if(plain!=null)Array.Clear(plain,0,plain.Length);}
    }
    static Dictionary<string,string> Config(string engine)
    {
        string p=Path.Combine(State,"tunnel-settings.txt");
        if(!File.Exists(p))throw new StartupFailure("CREDENTIAL_MISSING");
        string[] c=File.ReadAllLines(p);
        if(c.Length!=2||!Regex.IsMatch(c[0],@"\Atunnel_[A-Za-z0-9_-]+\z"))throw new StartupFailure("TUNNEL_ID_INVALID");
        return EnvironmentFor(Decode(c[1]),c[0],engine);
    }
    static Process Bridge(string engine,Uri uri,Dictionary<string,string> env,IntPtr job)
    {
        string token=Guid.NewGuid().ToString("N");
        var psi=new ProcessStartInfo(engine,"--socks-bridge"){WorkingDirectory=Root,UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};
        psi.EnvironmentVariables.Clear();
        foreach(var e in env)if(!Regex.IsMatch(e.Key,@"^(CONTROL_PLANE_API_KEY|CONTROL_PLANE_TUNNEL_ID|OPENAI_API_KEY|MCP_COMMAND)$",RegexOptions.IgnoreCase))psi.EnvironmentVariables[e.Key]=e.Value;
        psi.EnvironmentVariables["LOCAL_MCP_SOCKS_URL"]=uri.AbsoluteUri;psi.EnvironmentVariables["LOCAL_MCP_BRIDGE_TOKEN"]=token;
        Process p=null;
        try {
            p=Process.Start(psi);if(p==null)throw new StartupFailure("PROXY_START_FAILED");
            if(!AssignProcessToJobObject(job,p.Handle))throw new StartupFailure("JOB_ASSIGN_FAILED");
            p.ErrorDataReceived+=(s,e)=>{};p.BeginErrorReadLine();
            var line=p.StandardOutput.ReadLineAsync();
            int index=WaitHandle.WaitAny(new[]{((IAsyncResult)line).AsyncWaitHandle,stop},15000);
            if(index==1)throw new StartupFailure("STOP_REQUESTED");
            if(index!=0||line.IsFaulted||line.Result==null||!Regex.IsMatch(line.Result,@"\AREADY [0-9]{1,5}\z"))throw new StartupFailure("PROXY_START_FAILED");
            int port;if(!Int32.TryParse(line.Result.Substring(6),out port)||port<1||port>65535)throw new StartupFailure("PROXY_START_FAILED");
            env["TUNNEL_CLIENT_HTTP_PROXY"]="http://localmcp:"+token+"@127.0.0.1:"+port;
            Note("PROXY_BRIDGE_READY port="+port);
            return p;
        }catch{if(p!=null){try{if(!p.HasExited)p.Kill();}catch{}p.Dispose();}throw;}
    }
    static Process Proxy(string engine,Dictionary<string,string> env,IntPtr job)
    {
        string file=Path.Combine(Dir,"tunnel-proxy.txt");
        if(!File.Exists(file))return null;
        string text=File.ReadAllText(file).Trim();
        if(text.Length==0)return null;
        Uri u;
        if(!Uri.TryCreate(text,UriKind.Absolute,out u)||String.IsNullOrEmpty(u.Host)||u.Port<1)throw new StartupFailure("PROXY_INVALID");
        if(u.Scheme=="socks5"||u.Scheme=="socks5h")return Bridge(engine,u,env,job);
        if((u.Scheme!="http"&&u.Scheme!="https")||u.UserInfo.Length!=0||u.AbsolutePath!="/"||u.Query.Length!=0||u.Fragment.Length!=0)throw new StartupFailure("PROXY_INVALID");
        env["TUNNEL_CLIENT_HTTP_PROXY"]=u.AbsoluteUri;return null;
    }
    static int Run()
    {
        string runtime=Path.Combine(Root,"tunnel-client-runtime.exe"),engine=Path.Combine(Dir,"NetConfiger.Mcp.exe");
        if(!File.Exists(runtime)||!File.Exists(engine)){Report("failed","COMPONENT_MISSING",0);return 0;}
        int delay=5, consecutiveStartupFailures=0;
        while(!stop.WaitOne(0)){
            IntPtr job=IntPtr.Zero;Process tunnel=null,bridge=null;string reason="RUNTIME_EXITED";bool ready=false;int failures=0;var elapsed=Stopwatch.StartNew();
            try{
                Report("starting","CHECKING_CONFIGURATION",0);
                if(Occupied())throw new StartupFailure("PORT_OCCUPIED");
                var env=Config(engine);
                job=NewJob();
                bridge=Proxy(engine,env,job);
                if(stop.WaitOne(0))break;
                string tunnelLog=env["LOG_FILE"];
                if(File.Exists(tunnelLog)&&new FileInfo(tunnelLog).Length>10*1024*1024){string previous=tunnelLog+".previous";if(File.Exists(previous))File.Delete(previous);File.Move(tunnelLog,previous);}
                tunnel=Launch(runtime,"run",Root,env,job);
                env.Clear();
                Report("starting","WAITING_FOR_HEALTH",tunnel.Id);
                elapsed.Restart();
                while(!stop.WaitOne(1000)){
                    if(tunnel.HasExited){reason="RUNTIME_EXIT_"+tunnel.ExitCode;break;}
                    if(bridge!=null&&bridge.HasExited){reason="PROXY_EXITED";break;}
                    bool health=Healthy();
                    if(health){failures=0;if(!ready){ready=true;Report("running","LOCAL_READY",tunnel.Id);}}
                    else if(!ready&&elapsed.Elapsed.TotalSeconds>45){reason="STARTUP_TIMEOUT";break;}
                    else if(ready&&++failures>=8){reason="HEALTH_LOST";break;}
                }
                if(stop.WaitOne(0))break;
                if(ready&&elapsed.Elapsed.TotalSeconds>120)delay=5;
            }catch(StartupFailure e){
                reason=e.Code;
                if(reason=="STOP_REQUESTED"||stop.WaitOne(0))break;
                if(reason=="PORT_OCCUPIED"||reason=="CREDENTIAL_MISSING"||reason=="CREDENTIAL_INVALID"||reason=="CREDENTIAL_DECRYPT_FAILED"||reason=="TUNNEL_ID_INVALID"||reason=="PROXY_INVALID"||reason=="JOB_ASSIGN_FAILED"){
                    Report("failed",reason,0);return 0;
                }
            }catch(Exception e){reason="START_ERROR_"+e.GetType().Name+"_0x"+e.HResult.ToString("X8");Note("SUPERVISOR_EXCEPTION "+e.GetType().Name+" hresult=0x"+e.HResult.ToString("X8")+" stack="+(e.StackTrace??"").Replace("\r"," ").Replace("\n"," ")); }
            finally{
                if(job!=IntPtr.Zero){TerminateJobObject(job,1);CloseHandle(job);}
                if(tunnel!=null){try{tunnel.WaitForExit(3000);}catch{}tunnel.Dispose();}
                if(bridge!=null){try{bridge.WaitForExit(3000);}catch{}bridge.Dispose();}
            }
            if(stop.WaitOne(0))break;
            if(ready)consecutiveStartupFailures=0;else if(++consecutiveStartupFailures>=3){Report("failed",reason+"_STARTUP_RETRY_LIMIT",0);return 0;}
            Report("retrying",reason+"_RETRY_"+delay+"s",0);
            if(stop.WaitOne(delay*1000))break;
            delay=Math.Min(60,delay*2);
        }
        Report("stopped","USER_STOP",0);return 0;
    }
    [STAThread] static int Main(string[] args)
    {
        if(args.Length!=0)return 2;
        bool g=false,l=false;
        using(var global=new Mutex(false,GlobalName))
        using(var local=new Mutex(false,LocalName)){
            try{
                try{g=global.WaitOne(0);}catch(AbandonedMutexException){g=true;}
                if(!g){Note("DUPLICATE_START_BLOCKED");return 0;}
                try{l=local.WaitOne(0);}catch(AbandonedMutexException){l=true;}
                if(!l){Note("LEGACY_SUPERVISOR_ACTIVE");return 0;}
                stop=new EventWaitHandle(false,EventResetMode.ManualReset,StopName);stop.Reset();
                // The lifetime job includes this host and all inherited descendants. Never close its
                // non-inheritable handle manually: OS handle cleanup on host exit kills remaining members.
                lifetimeJob=NewJob();
                if(!AssignProcessToJobObject(lifetimeJob,Process.GetCurrentProcess().Handle)){Report("failed","HOST_JOB_ASSIGN_FAILED",0);return 0;}
                return Run();
            }catch(Exception e){Report("failed","HOST_ERROR_"+e.GetType().Name,0);return 1;}
            finally{if(stop!=null)stop.Dispose();if(l)local.ReleaseMutex();if(g)global.ReleaseMutex();}
        }
    }
    static IntPtr NewJob()
    {
        IntPtr j=CreateJobObject(IntPtr.Zero,null);
        if(j==IntPtr.Zero)throw new StartupFailure("JOB_CREATE_FAILED");
        var info=new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();info.BasicLimitInformation.LimitFlags=0x2000;
        if(!SetInformationJobObject(j,9,ref info,(uint)Marshal.SizeOf(typeof(JOBOBJECT_EXTENDED_LIMIT_INFORMATION)))){CloseHandle(j);throw new StartupFailure("JOB_CONFIG_FAILED");}
        return j;
    }
    static Process Launch(string exe,string arg,string cwd,Dictionary<string,string> env,IntPtr job)
    {
        var keys=new List<string>(env.Keys);keys.Sort(StringComparer.OrdinalIgnoreCase);
        var block=new StringBuilder();foreach(string key in keys)block.Append(key).Append('=').Append(env[key]).Append('\0');block.Append('\0');
        IntPtr e=Marshal.StringToHGlobalUni(block.ToString());
        var si=new STARTUPINFO();si.cb=Marshal.SizeOf(typeof(STARTUPINFO));
        PROCESS_INFORMATION pi;
        try{
            if(!CreateProcess(exe,new StringBuilder("\""+exe+"\" "+arg),IntPtr.Zero,IntPtr.Zero,false,0x08000000|0x00000400|0x00000004,e,cwd,ref si,out pi))throw new StartupFailure("RUNTIME_CREATE_"+Marshal.GetLastWin32Error());
            try{
                if(!AssignProcessToJobObject(job,pi.hProcess))throw new StartupFailure("JOB_ASSIGN_FAILED");
                var p=Process.GetProcessById((int)pi.dwProcessId);
                try {
                    // Cache a process handle while suspended; a fast-exiting process must retain its exit code.
                    var retainedHandle=p.Handle;
                    if(retainedHandle==IntPtr.Zero)throw new StartupFailure("RUNTIME_HANDLE_FAILED");
                    if(ResumeThread(pi.hThread)==UInt32.MaxValue)throw new StartupFailure("RUNTIME_RESUME_FAILED");
                    return p;
                }catch{p.Dispose();throw;}
            }catch{TerminateProcess(pi.hProcess,1);throw;}
            finally{CloseHandle(pi.hThread);CloseHandle(pi.hProcess);}
        }finally{for(int i=0;i<block.Length*2;i++)Marshal.WriteByte(e,i,0);Marshal.FreeHGlobal(e);}
    }
    [StructLayout(LayoutKind.Sequential)] struct BASIC {public long PerProcessUserTimeLimit,PerJobUserTimeLimit;public uint LimitFlags;public UIntPtr MinimumWorkingSetSize,MaximumWorkingSetSize;public uint ActiveProcessLimit;public UIntPtr Affinity;public uint PriorityClass,SchedulingClass;}
    [StructLayout(LayoutKind.Sequential)] struct IOCOUNTERS {public ulong ReadOperationCount,WriteOperationCount,OtherOperationCount,ReadTransferCount,WriteTransferCount,OtherTransferCount;}
    [StructLayout(LayoutKind.Sequential)] struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION {public BASIC BasicLimitInformation;public IOCOUNTERS IoInfo;public UIntPtr ProcessMemoryLimit,JobMemoryLimit,PeakProcessMemoryUsed,PeakJobMemoryUsed;}
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct STARTUPINFO {public int cb;public string lpReserved,lpDesktop,lpTitle;public int dwX,dwY,dwXSize,dwYSize,dwXCountChars,dwYCountChars,dwFillAttribute,dwFlags;public short wShowWindow,cbReserved2;public IntPtr lpReserved2,hStdInput,hStdOutput,hStdError;}
    [StructLayout(LayoutKind.Sequential)] struct PROCESS_INFORMATION {public IntPtr hProcess,hThread;public uint dwProcessId,dwThreadId;}
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern IntPtr CreateJobObject(IntPtr a,string n);
    [DllImport("kernel32.dll",SetLastError=true)]static extern bool SetInformationJobObject(IntPtr j,int c,ref JOBOBJECT_EXTENDED_LIMIT_INFORMATION i,uint n);
    [DllImport("kernel32.dll",SetLastError=true)]static extern bool AssignProcessToJobObject(IntPtr j,IntPtr p);
    [DllImport("kernel32.dll",SetLastError=true)]static extern bool TerminateJobObject(IntPtr j,uint c);
    [DllImport("kernel32.dll",SetLastError=true)]static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll",SetLastError=true)]static extern bool TerminateProcess(IntPtr p,uint c);
    [DllImport("kernel32.dll",SetLastError=true)]static extern uint ResumeThread(IntPtr t);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern bool CreateProcess(string app,StringBuilder cmd,IntPtr pa,IntPtr ta,bool inherit,uint flags,IntPtr env,string cwd,ref STARTUPINFO si,out PROCESS_INFORMATION pi);
}
