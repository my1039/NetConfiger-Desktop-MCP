using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
class MockTunnel {
 static void Main(string[] args){
  if(args.Length>0&&args[0]=="child"){Thread.Sleep(600000);return;}
  if(Environment.GetEnvironmentVariable("CONTROL_PLANE_API_KEY")!="fixture-only"||Environment.GetEnvironmentVariable("CONTROL_PLANE_TUNNEL_ID")!="tunnel_fixture")Environment.Exit(7);
  var child=Process.Start(new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName,"child"){UseShellExecute=false,CreateNoWindow=true});
  File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"fixture-child.pid"),child.Id.ToString());
  var listener=new TcpListener(IPAddress.Loopback,28789);listener.Start();
  while(true){using(var c=listener.AcceptTcpClient()){var s=c.GetStream();c.ReceiveTimeout=1000;var b=new byte[4096];try{s.Read(b,0,b.Length);}catch{}var json="{\"ready\":true,\"live\":true}";var body=Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nConnection: close\r\nContent-Length: "+json.Length+"\r\n\r\n"+json);s.Write(body,0,body.Length);}}
 }
}
