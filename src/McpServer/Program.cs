using McpServer;
using McpServer.Autostart;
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

ApiAutostartOptions autostart;
try
{
    autostart = ApiAutostartOptions.Resolve(
        builder.Configuration[ApiAutostartOptions.AutostartSetting], builder.Configuration[ApiAutostartOptions.PathSetting]);
}
catch (InvalidOperationException exception)
{
    Console.Error.WriteLine(exception.Message);
    return 1;
}

// Messages go to stderr: stdout is the MCP protocol.
static void Log(string message) => Console.Error.WriteLine(message);

var probe = new HttpApiHealthProbe(apiUrl);
builder.Services.AddSingleton<IApiLauncher>(new ApiLauncher(
    autostart,
    apiUrl,
    probe,
    new NamedMutexStartLock(NamedMutexStartLock.NameFor(apiUrl)),
    new DetachedProcessStarter(DetachedProcessStarter.DefaultLogDirectory, Log),
    () =>
    {
        var command = ApiCommandResolver.Resolve(autostart.ApiPath, AppContext.BaseDirectory, apiUrl, File.Exists, Directory.Exists, DotnetLocator.Find, out var error);
        if (command is null)
        {
            Log("MCPFM: " + error);
            throw new InvalidOperationException(error);
        }

        return command;
    },
    Log));
builder.Services.AddTransient<ApiUnreachableHandler>();
builder.Services.AddTransient<NumericRatingsHandler>();
builder.Services.AddHttpClient("FootballManagerApi", c =>
{
    c.BaseAddress = apiUrl;
    // The API only accepts writes that carry this header; a web page can't send it. Keep it in step with
    // RequireMcpClientForWrites (HeaderName/HeaderValue) in the API, which this project doesn't reference.
    c.DefaultRequestHeaders.Add("X-MCPFM-Client", "mcp");
    // The timeouts live in ApiUnreachableHandler (reads and writes apart); HttpClient's own would make a timeout
    // indistinguishable from a cancelled tool call.
    c.Timeout = Timeout.InfiniteTimeSpan;
}).AddHttpMessageHandler<NumericRatingsHandler>().AddHttpMessageHandler<ApiUnreachableHandler>();

builder.Services
    .AddMcpServer(o => o.ServerInfo = new Implementation { Name = "McpServer", Version = BuildInfo.Version })
    .WithStdioServerTransport()
    .WithToolsFromAssembly()
    .WithStructuredOutput();

// Warns (on stderr) when an API left running from an older install doesn't match this MCP server.
_ = ApiVersionCheck.CheckAsync(probe, BuildInfo.Version, Log);

await builder.Build().RunAsync();
return 0;
