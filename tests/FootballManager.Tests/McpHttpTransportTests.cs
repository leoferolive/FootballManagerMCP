using System.Net;
using System.Net.Http.Headers;
using McpServer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using ModelContextProtocol.Client;
using ModelContextProtocol.Server;
using Microsoft.Extensions.DependencyInjection;

namespace FootballManager.Tests;

public class McpHttpTransportTests
{
    private const string Token = "0123456789abcdef0123456789abcdef-token";

    private static async Task<Microsoft.AspNetCore.Builder.WebApplication> StartAsync(params string[] extraArgs)
    {
        string[] args = [$"--{TransportSettings.TokenSetting}={Token}", .. extraArgs];
        var app = McpHost.BuildHttp(args, b => b.WebHost.UseTestServer());
        await app.StartAsync();
        return app;
    }

    private static async Task<HttpStatusCode> PostMcpAsync(HttpClient client, string? authorization)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json"),
        };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        if (authorization is not null)
        {
            request.Headers.TryAddWithoutValidation("Authorization", authorization);
        }

        return (await client.SendAsync(request)).StatusCode;
    }

    [Fact]
    public async Task Health_answers_ok_without_a_token()
    {
        await using var app = await StartAsync();
        var response = await app.GetTestClient().GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("ok", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Bearer wrong-token-wrong-token-wrong-token")]
    [InlineData("Bearer ")]
    [InlineData("Basic 0123456789abcdef0123456789abcdef-token")]
    public async Task Mcp_without_a_valid_token_is_unauthorized(string? authorization)
    {
        await using var app = await StartAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, await PostMcpAsync(app.GetTestClient(), authorization));
    }

    [Fact]
    public async Task Other_paths_need_the_token_too()
    {
        await using var app = await StartAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.GetTestClient().GetAsync("/anything")).StatusCode);
    }

    [Fact]
    public async Task Mcp_with_the_right_token_gets_past_authentication()
    {
        await using var app = await StartAsync();
        var status = await PostMcpAsync(app.GetTestClient(), "Bearer " + Token);
        Assert.NotEqual(HttpStatusCode.Unauthorized, status);
    }

    private static async Task<IList<string>> ToolNamesAsync(Microsoft.AspNetCore.Builder.WebApplication app)
    {
        var http = app.GetTestClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        await using var client = await McpClient.CreateAsync(
            new HttpClientTransport(new HttpClientTransportOptions { Endpoint = new Uri("http://localhost/mcp") }, http));
        return (await client.ListToolsAsync()).Select(t => t.Name).ToList();
    }

    [Fact]
    public async Task Http_mode_lists_only_read_only_tools_by_default()
    {
        await using var app = await StartAsync();
        var names = await ToolNamesAsync(app);

        Assert.NotEmpty(names);
        Assert.Contains("get_squad", names);
        Assert.Contains("read_career_notes", names);
        foreach (var hidden in new[] { "continue_game", "write_career_note", "reply_to_message", "set_tactic", "set_training" })
        {
            Assert.DoesNotContain(hidden, names);
        }
    }

    [Fact]
    public async Task Readonly_false_exposes_every_tool_in_http_mode()
    {
        await using var all = await StartAsync($"--{TransportSettings.ReadOnlySetting}=false");
        await using var readOnly = await StartAsync();
        var allNames = await ToolNamesAsync(all);
        var readOnlyNames = await ToolNamesAsync(readOnly);

        Assert.Contains("continue_game", allNames);
        Assert.True(allNames.Count > readOnlyNames.Count);
        Assert.Subset(allNames.ToHashSet(), readOnlyNames.ToHashSet());
    }

    [Fact]
    public void Readonly_keeps_exactly_the_tools_marked_read_only()
    {
        var expected = typeof(McpHost).Assembly.GetTypes()
            .SelectMany(t => t.GetMethods())
            .Select(m => m.GetCustomAttributes(typeof(McpServerToolAttribute), false).Cast<McpServerToolAttribute>().FirstOrDefault())
            .Where(a => a is not null && a.ReadOnly)
            .Select(a => a!.Name!)
            .Order()
            .ToList();

        var services = new ServiceCollection();
        services.AddMcpServer().WithToolsFromAssembly(typeof(McpHost).Assembly);
        services.AddReadOnlyToolFilter();
        using var provider = services.BuildServiceProvider();
        var kept = provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<McpServerOptions>>().Value
            .ToolCollection!.Select(t => t.ProtocolTool.Name).Order().ToList();

        Assert.Equal(expected, kept);
        Assert.DoesNotContain("write_career_note", kept);
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("DELETE")]
    [InlineData("PUT")]
    public async Task Every_method_on_mcp_needs_the_token(string method)
    {
        await using var app = await StartAsync();
        using var request = new HttpRequestMessage(new HttpMethod(method), "/mcp");
        request.Headers.Accept.ParseAdd("text/event-stream");
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.GetTestClient().SendAsync(request)).StatusCode);
    }

    [Theory]
    [InlineData("/mcp/sse")]
    [InlineData("/mcp/message")]
    [InlineData("/sse")]
    [InlineData("/HEALTH/extra")]
    public async Task Legacy_sse_routes_and_health_lookalikes_need_the_token(string path)
    {
        await using var app = await StartAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.GetTestClient().GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.GetTestClient().PostAsync(path, new StringContent("{}"))).StatusCode);
    }

    [Fact]
    public async Task Health_only_answers_get()
    {
        await using var app = await StartAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.GetTestClient().PostAsync("/health", new StringContent("{}"))).StatusCode);
    }

    [Fact]
    public async Task Readonly_refuses_a_direct_call_of_a_hidden_tool()
    {
        await using var app = await StartAsync();
        var http = app.GetTestClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        await using var client = await McpClient.CreateAsync(
            new HttpClientTransport(new HttpClientTransportOptions { Endpoint = new Uri("http://localhost/mcp") }, http));

        // The SDK answers an unknown tool with a protocol error; nothing reaches the API (there is none in this test).
        var exception = await Assert.ThrowsAnyAsync<ModelContextProtocol.McpException>(() => client.CallToolAsync(
            "write_career_note", new Dictionary<string, object?> { ["save"] = "x", ["season"] = "2028", ["topic"] = "t", ["content"] = "c" }).AsTask());
        Assert.Contains("write_career_note", exception.Message);
    }

    [Fact]
    public void Readonly_filter_fails_closed_for_a_tool_without_annotations()
    {
        var services = new ServiceCollection();
        services.AddMcpServer()
            .WithTools([
                McpServerTool.Create(() => "no annotations", new McpServerToolCreateOptions { Name = "unannotated" }),
                McpServerTool.Create(() => "explicitly not read-only", new McpServerToolCreateOptions { Name = "writer", ReadOnly = false }),
                McpServerTool.Create(() => "read-only", new McpServerToolCreateOptions { Name = "reader", ReadOnly = true }),
            ]);
        services.AddReadOnlyToolFilter();
        using var provider = services.BuildServiceProvider();
        var kept = provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<McpServerOptions>>().Value
            .ToolCollection!.Select(t => t.ProtocolTool.Name).ToList();

        Assert.Equal(["reader"], kept);
    }

    [Theory]
    [InlineData(null, null, "required")]
    [InlineData("", null, "required")]
    [InlineData("short", null, "at least 32")]
    [InlineData("0123456789abcdef0123456789abcdef", "ftp://x", "http or https")]
    public void Http_settings_refuse_a_missing_or_weak_token_and_bad_urls(string? token, string? urls, string message) =>
        Assert.Contains(message, Assert.Throws<InvalidOperationException>(() => TransportSettings.ResolveHttp(token, urls)).Message);

    [Fact]
    public void Http_mode_refuses_to_start_without_a_token() =>
        Assert.Contains(TransportSettings.TokenSetting, Assert.Throws<InvalidOperationException>(() => McpHost.BuildHttp([])).Message);

    [Fact]
    public void Http_settings_default_url_is_loopback() =>
        Assert.Equal(["http://127.0.0.1:5130"], TransportSettings.ResolveHttp(Token, null).Urls);

    [Theory]
    [InlineData(null, McpTransport.Stdio)]
    [InlineData("", McpTransport.Stdio)]
    [InlineData("stdio", McpTransport.Stdio)]
    [InlineData("HTTP", McpTransport.Http)]
    public void Transport_defaults_to_stdio(string? value, McpTransport expected) =>
        Assert.Equal(expected, TransportSettings.ResolveTransport(value));

    [Fact]
    public void Unknown_transport_is_refused() =>
        Assert.Throws<InvalidOperationException>(() => TransportSettings.ResolveTransport("websocket"));

    [Theory]
    [InlineData(null, false, false)]
    [InlineData(null, true, true)]
    [InlineData("false", true, false)]
    [InlineData("true", false, true)]
    public void Readonly_default_depends_on_the_transport(string? value, bool defaultValue, bool expected) =>
        Assert.Equal(expected, TransportSettings.ResolveReadOnly(value, defaultValue));

    [Fact]
    public async Task The_process_exits_with_an_error_in_http_mode_without_a_token()
    {
        var dll = Path.Combine(AppContext.BaseDirectory, "mcp-server", "McpServer.dll");
        var host = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH");
        var info = new System.Diagnostics.ProcessStartInfo(!string.IsNullOrEmpty(host) && File.Exists(host) ? host : "dotnet")
        {
            ArgumentList = { dll },
            RedirectStandardError = true,
            RedirectStandardOutput = true,
        };
        info.Environment[TransportSettings.TransportSetting] = "http";
        info.Environment.Remove(TransportSettings.TokenSetting);
        using var process = System.Diagnostics.Process.Start(info)!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var error = await process.StandardError.ReadToEndAsync(timeout.Token);
        await process.WaitForExitAsync(timeout.Token);

        Assert.Equal(1, process.ExitCode);
        Assert.Contains(TransportSettings.TokenSetting, error);
    }
}
