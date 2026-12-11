using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace NetConfiger.Mcp;

internal static class SocksBridge
{
    private static byte[] Bytes(string s)=>Encoding.UTF8.GetBytes(s);
    internal static async Task RunAsync(Uri upstream,string token,CancellationToken stop)
    {
        if(upstream.Scheme is not ("socks5" or "socks5h")||upstream.Port<1||string.IsNullOrWhiteSpace(token))
            throw new ArgumentException("Invalid SOCKS bridge configuration.");
        var userInfo=upstream.UserInfo.Split(':',2);
        byte[] user=Bytes(Uri.UnescapeDataString(userInfo[0])), pass=Bytes(userInfo.Length>1?Uri.UnescapeDataString(userInfo[1]):"");
        if(user.Length>255||pass.Length>255||(user.Length==0&&pass.Length>0))throw new ArgumentException("Invalid SOCKS credential length.");
        byte[] expected=Bytes("Basic "+Convert.ToBase64String(Bytes("localmcp:"+token)));
        var listener=new TcpListener(IPAddress.Loopback,0);
        using var slots=new SemaphoreSlim(64,64);
        listener.Start(64);
        Console.WriteLine("READY "+((IPEndPoint)listener.LocalEndpoint).Port);
        try {
            while(!stop.IsCancellationRequested) {
                await slots.WaitAsync(stop);
                TcpClient client;
                try {client=await listener.AcceptTcpClientAsync(stop);}
                catch {slots.Release();throw;}
                _=Handle(client,upstream,user,pass,expected,stop).ContinueWith(_=>slots.Release(),TaskScheduler.Default);
            }
        } catch(OperationCanceledException) when(stop.IsCancellationRequested) {}
        finally {listener.Stop();}
    }
    private static async Task<string> Header(Stream s,CancellationToken ct)
    {
        var bytes=new List<byte>();var b=new byte[1];
        while(bytes.Count<16384){
            await s.ReadExactlyAsync(b,ct);bytes.Add(b[0]);
            int n=bytes.Count;
            if(n>=4&&bytes[n-4]==13&&bytes[n-3]==10&&bytes[n-2]==13&&bytes[n-1]==10)return Encoding.ASCII.GetString(bytes.ToArray());
        }
        throw new IOException("Header too long.");
    }
    private static Task Send(Stream s,string value,CancellationToken ct)=>s.WriteAsync(Bytes(value),ct).AsTask();
    private static async Task<byte[]> Read(Stream s,int n,CancellationToken ct){var b=new byte[n];await s.ReadExactlyAsync(b,ct);return b;}
    private static async Task Handle(TcpClient client,Uri upstream,byte[] user,byte[] pass,byte[] expected,CancellationToken stop)
    {
        using(client)
        using(var remote=new TcpClient())
        using(var handshake=CancellationTokenSource.CreateLinkedTokenSource(stop))
        {
            handshake.CancelAfter(TimeSpan.FromSeconds(15));
            var ct=handshake.Token;
            var c=client.GetStream();
            bool established=false;
            try {
                var lines=(await Header(c,ct)).Split("\r\n",StringSplitOptions.None);
                var req=lines[0].Split(' ',StringSplitOptions.RemoveEmptyEntries);
                if(req.Length!=3||req[0]!="CONNECT"){await Send(c,"HTTP/1.1 405 Method Not Allowed\r\nConnection: close\r\n\r\n",ct);return;}
                var auth=lines.Skip(1).Where(x=>x.StartsWith("Proxy-Authorization:",StringComparison.OrdinalIgnoreCase)).Select(x=>x[(x.IndexOf(':')+1)..].Trim()).ToArray();
                if(auth.Length!=1||!CryptographicOperations.FixedTimeEquals(Bytes(auth[0]),expected)){
                    await Send(c,"HTTP/1.1 407 Proxy Authentication Required\r\nProxy-Authenticate: Basic realm=\"NetConfiger\"\r\nConnection: close\r\n\r\n",ct);return;
                }
                if(!Uri.TryCreate("http://"+req[1],UriKind.Absolute,out var target)||target.UserInfo.Length>0||target.AbsolutePath!="/"||target.Query.Length>0||target.Fragment.Length>0||target.Port<1)
                    throw new IOException("Invalid target.");
                string host=target.IdnHost.Trim('[',']');
                if(!Regex.IsMatch(host,@"^[a-zA-Z0-9.:-]+$"))throw new IOException("Invalid host.");
                var domain=Encoding.ASCII.GetBytes(host);if(domain.Length is <1 or >255)throw new IOException("Invalid host length.");
                await remote.ConnectAsync(upstream.IdnHost.Trim('[',']'),upstream.Port,ct);
                var s=remote.GetStream();
                byte method=(byte)(user.Length==0?0:2);
                await s.WriteAsync(new byte[]{5,1,method},ct);
                var reply=await Read(s,2,ct);if(reply[0]!=5||reply[1]!=method)throw new IOException("SOCKS method rejected.");
                if(method==2){
                    byte[] credentials=new byte[]{1,(byte)user.Length}.Concat(user).Concat(new byte[]{(byte)pass.Length}).Concat(pass).ToArray();
                    try{await s.WriteAsync(credentials,ct);}finally{CryptographicOperations.ZeroMemory(credentials);}
                    reply=await Read(s,2,ct);if(reply[0]!=1||reply[1]!=0)throw new IOException("SOCKS authentication rejected.");
                }
                // Destination DNS is resolved by the configured upstream SOCKS server.
                await s.WriteAsync(new byte[]{5,1,0,3,(byte)domain.Length}.Concat(domain).Concat(new byte[]{(byte)(target.Port>>8),(byte)target.Port}).ToArray(),ct);
                reply=await Read(s,4,ct);
                if(reply[0]!=5||reply[1]!=0||reply[2]!=0)throw new IOException("SOCKS connect rejected.");
                int n=reply[3] switch {1=>4,4=>16,3=>(await Read(s,1,ct))[0],_=>throw new IOException("Invalid SOCKS reply.")};
                await Read(s,n+2,ct);
                await Send(c,"HTTP/1.1 200 Connection Established\r\n\r\n",ct);
                established=true;
                using var relay=CancellationTokenSource.CreateLinkedTokenSource(stop);
                var a=Relay(c,s,remote.Client,relay.Token);var b=Relay(s,c,client.Client,relay.Token);
                var first=await Task.WhenAny(a,b);
                if(first.IsFaulted||first.IsCanceled)relay.Cancel();
                await Task.WhenAll(a,b);
            } catch {
                if(!established)try{await Send(c,"HTTP/1.1 502 Bad Gateway\r\nConnection: close\r\n\r\n",ct);}catch{}
            }
        }
    }
    private static async Task Relay(Stream input,Stream output,Socket dest,CancellationToken ct)
    {
        await input.CopyToAsync(output,81920,ct);
        try{dest.Shutdown(SocketShutdown.Send);}catch(SocketException){}
    }
}
