using McpServer;
using ModelContextProtocol.Protocol;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var builder = Host.CreateApplicationBuilder(args);
builder.Logging.ClearProviders();

// Resolved here, not inside the HttpClient factory lambda: that runs on the first tool call, where a bad value would
// surface as a generic tool error with nothing on stderr. Here it stops the server before the MCP host starts.
Uri apiUrl;
try
{
    apiUrl = ApiEndpoint.Resolve(builder.Configuration[ApiEndpoint.SettingName]);
}
catch (InvalidOperationException exception)
{
    Console.Error.WriteLine(exception.Message);
    return 1;
}

builder.Services.AddTransient<ApiUnreachableHandler>();
builder.Services.AddHttpClient("FootballManagerApi", c =>
{
    c.BaseAddress = apiUrl;
    // The API only accepts writes that carry this header; a web page can't send it. Keep it in step with
    // RequireMcpClientForWrites (HeaderName/HeaderValue) in the API, which this project doesn't reference.
    c.DefaultRequestHeaders.Add("X-MCPFM-Client", "mcp");
    // The timeouts live in ApiUnreachableHandler (reads and writes apart); HttpClient's own would make a timeout
    // indistinguishable from a cancelled tool call.
    c.Timeout = Timeout.InfiniteTimeSpan;
}).AddHttpMessageHandler<ApiUnreachableHandler>();

builder.Services
    .AddMcpServer(o => o.ServerInfo = new Implementation { Name = "McpServer", Version = BuildInfo.Version })
    .WithStdioServerTransport()
    .WithToolsFromAssembly();

await builder.Build().RunAsync();
return 0;
