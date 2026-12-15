using McpServer.Autostart;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.AspNetCore;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace McpServer;

/// <summary>Builds the two ways to host the MCP server: stdio (default) and HTTP with a bearer token.</summary>
public static class McpHost
{
    /// <summary>The named HttpClient the career-notes tools use (see MCPFM_NOTES_API_URL).</summary>
    public const string CareerNotesClient = "CareerNotesApi";

    // Messages go to stderr: with stdio, stdout is the MCP protocol.
    private static void Log(string message) => Console.Error.WriteLine(message);

    /// <summary>The stdio host, as the server always ran. <paramref name="readOnly"/> hides the tools that change anything.</summary>
    public static IHost BuildStdio(string[] args, bool readOnly)
    {
        var builder = Host.CreateApplicationBuilder(args);
        builder.Logging.ClearProviders();
        var probe = AddApiClient(builder.Services, builder.Configuration);
        builder.Services
            .AddMcpServer(o => o.ServerInfo = new Implementation { Name = "McpServer", Version = BuildInfo.Version })
            .WithStdioServerTransport()
            .WithToolsFromAssembly()
            .WithStructuredOutput();
        if (readOnly)
        {
            builder.Services.AddReadOnlyToolFilter();
        }

        // Warns (on stderr) when an API left running from an older install doesn't match this MCP server.
        _ = ApiVersionCheck.CheckAsync(probe, BuildInfo.Version, Log);
        return builder.Build();
    }

    /// <summary>
    /// The HTTP host: stateless Streamable HTTP at /mcp, every request but GET /health needing the bearer token.
    /// Throws <see cref="InvalidOperationException"/> for a bad setting, naming it. <paramref name="configure"/> lets tests
    /// swap the server.
    /// </summary>
    public static WebApplication BuildHttp(string[] args, Action<WebApplicationBuilder>? configure = null)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.Logging.ClearProviders();
        builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);

        var http = TransportSettings.ResolveHttp(
            builder.Configuration[TransportSettings.TokenSetting], builder.Configuration[TransportSettings.UrlsSetting]);
        var readOnly = TransportSettings.ResolveReadOnly(builder.Configuration[TransportSettings.ReadOnlySetting], defaultValue: true);

        builder.WebHost.UseUrls(http.Urls);
        var probe = AddApiClient(builder.Services, builder.Configuration);
        builder.Services
            .AddMcpServer(o => o.ServerInfo = new Implementation { Name = "McpServer", Version = BuildInfo.Version })
            .WithHttpTransport(o => o.Stateless = true)
            .WithToolsFromAssembly()
            .WithStructuredOutput();
        if (readOnly)
        {
            builder.Services.AddReadOnlyToolFilter();
        }

        configure?.Invoke(builder);
        var app = builder.Build();
        app.UseBearerToken(http.Token);
        app.MapMcp("/mcp");
        _ = ApiVersionCheck.CheckAsync(probe, BuildInfo.Version, Log);
        return app;
    }

    /// <summary>
    /// Removes from the registered tools every one that isn't marked ReadOnly, so a client doesn't see them at all. A tool
    /// that only simulates with dryRun is a write tool (not marked ReadOnly) and goes too.
    /// </summary>
    public static IServiceCollection AddReadOnlyToolFilter(this IServiceCollection services) =>
        services.PostConfigure<McpServerOptions>(o =>
        {
            var writers = o.ToolCollection?.Where(t => t.ProtocolTool.Annotations?.ReadOnlyHint != true).ToList() ?? [];
            foreach (var tool in writers)
            {
                o.ToolCollection!.Remove(tool);
            }
        });

    /// <summary>Registers the API client, its handlers and the launcher; returns the health probe.</summary>
    private static HttpApiHealthProbe AddApiClient(IServiceCollection services, IConfiguration configuration)
    {
        // Resolved here, not inside the HttpClient factory lambda: that runs on the first tool call, where a bad value would
        // surface as a generic tool error with nothing on stderr. Here it stops the server before the MCP host starts.
        var apiUrl = ApiEndpoint.Resolve(configuration[ApiEndpoint.SettingName]);
        var autostart = ApiAutostartOptions.Resolve(
            configuration[ApiAutostartOptions.AutostartSetting], configuration[ApiAutostartOptions.PathSetting]);

        var probe = new HttpApiHealthProbe(apiUrl);
        services.AddSingleton<IApiLauncher>(new ApiLauncher(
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
        services.AddTransient<ApiUnreachableHandler>();
        services.AddTransient<NumericRatingsHandler>();
        // The career-notes tools' client. With MCPFM_NOTES_API_URL it talks to that API (a central notes server) directly: no
        // auto-start (it isn't the game's API), a timeout that covers a git pull/push there. Without it, it is the game API's
        // client, so nothing changes for a single-machine setup.
        var notesUrl = ApiEndpoint.ResolveNotes(configuration[ApiEndpoint.NotesSettingName]);

        if (notesUrl is null)
        {
            services.AddHttpClient(CareerNotesClient, c =>
            {
                c.BaseAddress = apiUrl;
                c.DefaultRequestHeaders.Add("X-MCPFM-Client", "mcp");
                c.Timeout = Timeout.InfiniteTimeSpan;
            }).AddHttpMessageHandler<NumericRatingsHandler>().AddHttpMessageHandler<ApiUnreachableHandler>();
        }
        else
        {
            services.AddHttpClient(CareerNotesClient, c =>
            {
                c.BaseAddress = notesUrl;
                c.DefaultRequestHeaders.Add("X-MCPFM-Client", "mcp");
                c.Timeout = TimeSpan.FromSeconds(120);
            });
        }

        services.AddHttpClient("FootballManagerApi", c =>
        {
            c.BaseAddress = apiUrl;
            // The API only accepts writes that carry this header; a web page can't send it. Keep it in step with
            // RequireMcpClientForWrites (HeaderName/HeaderValue) in the API, which this project doesn't reference.
            c.DefaultRequestHeaders.Add("X-MCPFM-Client", "mcp");
            // The timeouts live in ApiUnreachableHandler (reads and writes apart); HttpClient's own would make a timeout
            // indistinguishable from a cancelled tool call.
            c.Timeout = Timeout.InfiniteTimeSpan;
        }).AddHttpMessageHandler<NumericRatingsHandler>().AddHttpMessageHandler<ApiUnreachableHandler>();
        return probe;
    }
}
