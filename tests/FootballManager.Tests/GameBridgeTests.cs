using System.Text.Json;
using FootballManager.Infrastructure.Clients;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FootballManager.Tests;

public class GameBridgeTests
{
    private readonly RecordingHandler _plugin = new();
    private readonly GameBridge _bridge;

    public GameBridgeTests()
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(_plugin) { BaseAddress = new Uri("http://localhost:5121") });
        _bridge = new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState());
    }

    // A web page can't send a custom header to localhost without a CORS check the plugin never answers: writes carry
    // one, so only this client can change the game. HTTP.sys also refuses a POST that doesn't state its length.
    private const string AllowedCheck = "{\"allowed\":true,\"reason\":null,\"date\":\"2028-07-11\"}";

    private RouteHandler _routes = null!;

    private GameBridge BridgeAnswering(string writeCheck)
    {
        var handler = new RouteHandler(path => path.StartsWith("/write-check") ? writeCheck : "{}");
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(handler) { BaseAddress = new Uri("http://localhost:5121") });
        _routes = handler;
        return new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState());
    }

    // A long change stops when the game's date moves: the first write reads the date, each write carries it.
    [Fact]
    public async Task Every_write_of_a_request_carries_the_date_its_first_write_began_on()
    {
        var bridge = BridgeAnswering(AllowedCheck);

        await bridge.WriteAsync<JsonElement>("/set?path=X&value=1&confirm=true", CancellationToken.None);
        await bridge.WriteAsync<JsonElement>("/move?index=1&confirm=true", CancellationToken.None);

        Assert.Equal(
            ["/write-check?timeoutMs=3000", "/set?path=X&value=1&confirm=true&expectDate=2028-07-11", "/move?index=1&confirm=true&expectDate=2028-07-11"],
            _routes.Paths);
    }

    [Fact]
    public async Task A_refusal_by_the_plugin_stops_the_write_before_it_is_sent_with_the_plugins_reason()
    {
        var bridge = BridgeAnswering("{\"allowed\":false,\"reason\":\"The game is in the state 'Processing'.\",\"date\":\"2028-07-11\"}");

        var exception = await Assert.ThrowsAsync<FootballManager.Application.Exceptions.GameRejectedException>(
            () => bridge.WriteAsync<JsonElement>("/set?path=X&value=1&confirm=true", CancellationToken.None));

        Assert.Contains("Processing", exception.Message);
        Assert.Equal(["/write-check?timeoutMs=3000"], _routes.Paths);
    }

    // The plugin re-checks at the moment of the write (a Continue clicked after the first check) and refuses with a 400:
    // that reaches the caller as the game's reason, not as an unreachable game.
    [Fact]
    public async Task A_refusal_at_the_moment_of_the_write_is_the_plugins_reason()
    {
        var reason = "The game changed while this write was being prepared; nothing was written. The game is in the state 'Processing'.";
        var handler = new RouteHandler(path => path.StartsWith("/write-check") ? AllowedCheck : reason,
            path => path.StartsWith("/write-check") ? System.Net.HttpStatusCode.OK : System.Net.HttpStatusCode.BadRequest);
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(handler) { BaseAddress = new Uri("http://localhost:5121") });
        var bridge = new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState());

        var exception = await Assert.ThrowsAsync<FootballManager.Application.Exceptions.GameRejectedException>(
            () => bridge.WriteAsync<JsonElement>("/set?path=X&value=1&confirm=true", CancellationToken.None));

        Assert.Equal(reason, exception.Message);
    }

    [Fact]
    public async Task A_plugin_that_cannot_say_fails_closed()
    {
        var bridge = BridgeAnswering("{}");

        await Assert.ThrowsAsync<FootballManager.Application.Exceptions.GameRejectedException>(
            () => bridge.WriteAsync<JsonElement>("/set?path=X&confirm=true", CancellationToken.None));
    }

    // An old plugin has no /write-check (404): say to update it, rather than fail with a generic "couldn't answer".
    [Fact]
    public async Task An_old_plugin_without_write_check_is_told_to_update_and_nothing_is_written()
    {
        var handler = new RouteHandler(_ => "{}", path => path.StartsWith("/write-check") ? System.Net.HttpStatusCode.NotFound : System.Net.HttpStatusCode.OK);
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(handler) { BaseAddress = new Uri("http://localhost:5121") });
        var bridge = new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState());

        var exception = await Assert.ThrowsAsync<FootballManager.Application.Exceptions.GameRejectedException>(
            () => bridge.WriteAsync<JsonElement>("/set?path=X&confirm=true", CancellationToken.None));

        Assert.Contains("predates this API", exception.Message);
        Assert.Contains(">= 0.14.0", exception.Message);
        Assert.Equal(["/write-check?timeoutMs=3000"], handler.Paths);
    }

    [Fact]
    public async Task A_dry_run_is_neither_checked_nor_stamped()
    {
        var bridge = BridgeAnswering(AllowedCheck);

        await bridge.WriteAsync<JsonElement>("/move?index=1&dryRun=true", CancellationToken.None);

        Assert.Equal(["/move?index=1&dryRun=true"], _routes.Paths);
    }

    [Fact]
    public async Task Writes_go_as_POST_with_the_plugins_header_and_a_length()
    {
        var bridge = BridgeAnswering(AllowedCheck);
        await bridge.WriteAsync<JsonElement>("/set?path=X&value=1&confirm=true", CancellationToken.None);

        var request = Assert.Single(_routes.Requests, r => r.Method == HttpMethod.Post);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("true", request.Headers["X-MCPFM-Write"]);
        Assert.Equal(0, request.ContentLength);
    }

    [Fact]
    public async Task Reads_go_as_plain_GETs()
    {
        await _bridge.GetJsonAsync<JsonElement>("/status", CancellationToken.None);

        var request = Assert.Single(_plugin.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.False(request.Headers.ContainsKey("X-MCPFM-Write"));
    }
}
