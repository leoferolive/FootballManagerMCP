using McpServer;
using ModelContextProtocol.Protocol;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var builder = Host.CreateApplicationBuilder(args);
builder.Logging.ClearProviders();

builder.Services.AddTransient<ApiUnreachableHandler>();
builder.Services.AddHttpClient("FootballManagerApi", c =>
{
    c.BaseAddress = new Uri("http://localhost:5120");
    // The API only accepts writes that carry this header; a web page can't send it. Keep it in step with
    // RequireMcpClientForWrites (HeaderName/HeaderValue) in the API, which this project doesn't reference.
    c.DefaultRequestHeaders.Add("X-MCPFM-Client", "mcp");
    c.Timeout = ApiUnreachableHandler.RequestTimeout;
}).AddHttpMessageHandler<ApiUnreachableHandler>();

builder.Services
    .AddMcpServer(o => o.ServerInfo = new Implementation { Name = "McpServer", Version = BuildInfo.Version })
    .WithStdioServerTransport()
    .WithToolsFromAssembly();

await builder.Build().RunAsync();
