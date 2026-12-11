using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
class SupervisorHost {
 [STAThread] static int Main(string[] args) {
  string dir=AppDomain.CurrentDomain.BaseDirectory;
  string log=Path.Combine(dir,"host.log");
  bool owned=false;
  using(var mutex=new Mutex(false,@"Local\OpenAI-Local-Desktop-MCP-Host-v1")){
   try {try{owned=mutex.WaitOne(0);}catch(AbandonedMutexException){owned=true;} if(!owned)return 0;
    var p=new ProcessStartInfo();
    p.FileName=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),@"WindowsPowerShell\v1.0\powershell.exe");
    p.Arguments="-NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File \""+Path.Combine(dir,"supervisor.ps1")+"\"";
    p.WorkingDirectory=Directory.GetParent(dir).FullName;
    p.UseShellExecute=false; p.CreateNoWindow=true; p.WindowStyle=ProcessWindowStyle.Hidden;
    File.AppendAllText(log,DateTime.Now.ToString("o")+" starting hidden supervisor"+Environment.NewLine);
    using(var child=Process.Start(p)){child.WaitForExit();return child.ExitCode;}
   }catch(Exception e){File.AppendAllText(log,DateTime.Now.ToString("o")+" "+e.GetType().Name+Environment.NewLine);return 1;}
   finally{if(owned)mutex.ReleaseMutex();}
  }
 }
}
