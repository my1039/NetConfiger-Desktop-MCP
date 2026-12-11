using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;

namespace NetConfiger.Mcp;
internal static class Program
{
    public static async Task Main(string[] args)
    {
        var bridge = args.Length==1 && args[0]=="--socks-bridge";
        var upstream = bridge?Environment.GetEnvironmentVariable("LOCAL_MCP_SOCKS_URL"):null;
        var token = bridge?Environment.GetEnvironmentVariable("LOCAL_MCP_BRIDGE_TOKEN"):null;
        // Do not make the control-plane or proxy credentials available to tool children.
        foreach (var key in new[]{"CONTROL_PLANE_API_KEY","CONTROL_PLANE_TUNNEL_ID","OPENAI_API_KEY","TUNNEL_CLIENT_HTTP_PROXY","CONTROL_PLANE_HTTP_PROXY","LOCAL_MCP_SOCKS_URL","LOCAL_MCP_BRIDGE_TOKEN"})
            Environment.SetEnvironmentVariable(key, null);
        if(bridge) {
            using var stop=new CancellationTokenSource();
            Console.CancelKeyPress+=(s,e)=>{e.Cancel=true;stop.Cancel();};
            _=Task.Run(async()=>{while(await Console.In.ReadAsync(new char[1024])!=0){}stop.Cancel();});
            await SocksBridge.RunAsync(new Uri(upstream??throw new ArgumentException("Missing proxy")),token??throw new ArgumentException("Missing token"),stop.Token);
            return;
        }
        using var sessions = new Sessions();
        var builder = Host.CreateEmptyApplicationBuilder(settings: null);
        builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);
        builder.Services.AddSingleton(sessions);
        builder.Services.AddSingleton<LocalApproval>();
        builder.Services.AddMcpServer().WithStdioServerTransport().WithTools<LocalTools>();
        await builder.Build().RunAsync();
    }
}
