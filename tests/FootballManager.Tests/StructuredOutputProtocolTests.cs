using System.IO.Pipelines;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using McpServer;
using McpServer.Tools;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using NSubstitute;

namespace FootballManager.Tests;

/// <summary>
/// Structured output (#15) end to end over an in-memory transport, at both protocol versions the server negotiates:
/// tools/list carries the outputSchema of the tools that have one, a successful call returns the API's JSON both as text
/// and as structuredContent, and errors and tools without a schema stay text only.
/// </summary>
public class StructuredOutputProtocolTests
{
    private const string StatusJson = """{"plugin":{"reachable":true},"save":{"loaded":true,"name":"Test"},"writes":{"allowed":false,"reason":"Read only"}}""";

    [Theory]
    [InlineData("2025-06-18")]
    [InlineData("2025-11-25")]
    public async Task Tools_list_advertises_the_output_schema_only_for_tools_that_have_one(string protocolVersion)
    {
        await using var session = await Session.StartAsync(protocolVersion);

        var tools = await session.Client.ListToolsAsync(cancellationToken: session.Token);

        Assert.Equal(protocolVersion, session.Client.NegotiatedProtocolVersion);
        var status = tools.Single(t => t.Name == "get_game_status").ProtocolTool;
        Assert.NotNull(status.OutputSchema);
        Assert.Equal("object", status.OutputSchema.Value.GetProperty("type").GetString());
        Assert.True(status.OutputSchema.Value.GetProperty("properties").TryGetProperty("writes", out _));
        Assert.Null(tools.Single(t => t.Name == "get_inbox").ProtocolTool.OutputSchema);
    }

    [Theory]
    [InlineData("2025-06-18")]
    [InlineData("2025-11-25")]
    public async Task A_call_returns_the_JSON_as_text_and_as_structured_content(string protocolVersion)
    {
        await using var session = await Session.StartAsync(protocolVersion);

        var result = await session.Client.CallToolAsync("get_game_status", cancellationToken: session.Token);

        Assert.NotEqual(true, result.IsError);
        var text = Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(StatusJson), JsonNode.Parse(text)));
        Assert.NotNull(result.StructuredContent);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(StatusJson), JsonNode.Parse(result.StructuredContent.Value.GetRawText())));
    }

    [Theory]
    [InlineData("2025-06-18")]
    [InlineData("2025-11-25")]
    public async Task A_call_after_tools_list_still_returns_an_object_as_structured_content(string protocolVersion)
    {
        await using var session = await Session.StartAsync(protocolVersion);

        // A client lists the tools first; that sets OutputSchema on the shared tool, after which the SDK itself fills
        // StructuredContent with the string result as a JSON string (a client rejects it: "data must be object").
        var tools = await session.Client.ListToolsAsync(cancellationToken: session.Token);
        var schema = tools.Single(t => t.Name == "get_game_status").ProtocolTool.OutputSchema;
        var result = await session.Client.CallToolAsync("get_game_status", cancellationToken: session.Token);

        Assert.NotNull(schema);
        Assert.NotNull(result.StructuredContent);
        Assert.Equal(JsonValueKind.Object, result.StructuredContent.Value.ValueKind);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(StatusJson), JsonNode.Parse(result.StructuredContent.Value.GetRawText())));
        Assert.Equal(StatusJson, Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text);
    }

    [Fact]
    public void A_non_object_body_drops_a_non_object_structured_content()
    {
        var result = new CallToolResult
        {
            Content = [new TextContentBlock { Text = "plain text" }],
            StructuredContent = JsonSerializer.SerializeToElement("plain text"),
        };

        StructuredOutput.AddStructuredContent(result);

        Assert.Null(result.StructuredContent);
        Assert.Equal("plain text", Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text);
    }

    [Fact]
    public async Task An_error_stays_text_only()
    {
        await using var session = await Session.StartAsync("2025-11-25");

        var result = await session.Client.CallToolAsync("get_squad", cancellationToken: session.Token);

        Assert.True(result.IsError);
        Assert.Null(result.StructuredContent);
    }

    [Fact]
    public async Task A_tool_without_a_schema_returns_no_structured_content()
    {
        await using var session = await Session.StartAsync("2025-11-25");

        var result = await session.Client.CallToolAsync("get_inbox", cancellationToken: session.Token);

        Assert.NotEqual(true, result.IsError);
        Assert.Null(result.StructuredContent);
        Assert.Single(result.Content);
    }

    private sealed class Session : IAsyncDisposable
    {
        private readonly CancellationTokenSource _cts;
        private readonly ServiceProvider _provider;

        private Session(CancellationTokenSource cts, ServiceProvider provider, McpClient client)
        {
            _cts = cts;
            _provider = provider;
            Client = client;
        }

        public McpClient Client { get; }

        public CancellationToken Token => _cts.Token;

        public static async Task<Session> StartAsync(string protocolVersion)
        {
            var handler = new RouteHandler(
                path => path.StartsWith("/api/v1/status", StringComparison.Ordinal) ? StatusJson : """{"title":"No save","status":409}""",
                path => path.StartsWith("/api/v1/squad", StringComparison.Ordinal) ? HttpStatusCode.Conflict : HttpStatusCode.OK);
            var factory = Substitute.For<IHttpClientFactory>();
            factory.CreateClient("FootballManagerApi").Returns(_ => new HttpClient(handler) { BaseAddress = new Uri("http://localhost:5120") });

            var clientToServer = new Pipe();
            var serverToClient = new Pipe();
            var services = new ServiceCollection();
            services.AddSingleton(factory);
            services.AddMcpServer()
                .WithStreamServerTransport(clientToServer.Reader.AsStream(), serverToClient.Writer.AsStream())
                .WithTools([typeof(StatusTools), typeof(SquadTools), typeof(InboxTools)])
                .WithStructuredOutput();
            var provider = services.BuildServiceProvider();
            var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var server = provider.GetRequiredService<ModelContextProtocol.Server.McpServer>();
            _ = server.RunAsync(cts.Token);

            var client = await McpClient.CreateAsync(
                new StreamClientTransport(clientToServer.Writer.AsStream(), serverToClient.Reader.AsStream()),
                new McpClientOptions { ProtocolVersion = protocolVersion },
                cancellationToken: cts.Token);
            return new Session(cts, provider, client);
        }

        public async ValueTask DisposeAsync()
        {
            await _cts.CancelAsync();
            await Client.DisposeAsync();
            await _provider.DisposeAsync();
        }
    }
}
