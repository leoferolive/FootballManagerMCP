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

    // A busy game answers some rows before it has built their values: Villa's squad came back with only names.
    private const string PendingRow = """{ "count": 1, "items": [ { "values": { "Name": "Zion Suzuki" }, "pending": ["Appearances", "Goals"] } ] }""";
    private const string AnsweredRow = """{ "count": 1, "items": [ { "values": { "Name": "Zion Suzuki", "Appearances": 21, "Goals": 0 } } ] }""";

    private (GameBridge Bridge, RouteHandler Handler) BridgeReading(params string[] answers)
    {
        var reads = 0;
        var handler = new RouteHandler(_ => answers[Math.Min(reads++, answers.Length - 1)]);
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(handler) { BaseAddress = new Uri("http://localhost:5121") });
        return (new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState()), handler);
    }

    [Fact]
    public async Task A_list_left_pending_is_read_once_more()
    {
        var (bridge, handler) = BridgeReading(PendingRow, AnsweredRow);

        var list = await bridge.GetListAnsweredAsync<JsonElement>(BridgeQuery.FromHuman().List("Players"), CancellationToken.None);

        Assert.Equal(2, handler.Paths.Count);
        Assert.Equal(21, list.Items[0].Values.GetProperty("Appearances").GetInt32());
        Assert.Empty(GameBridge.Unanswered(list));
    }

    [Fact]
    public async Task A_list_fully_answered_is_read_once()
    {
        var (bridge, handler) = BridgeReading(AnsweredRow);

        await bridge.GetListAnsweredAsync<JsonElement>(BridgeQuery.FromHuman().List("Players"), CancellationToken.None);

        Assert.Single(handler.Paths);
    }

    [Fact]
    public async Task Paths_still_pending_after_the_second_read_are_named()
    {
        var (bridge, handler) = BridgeReading(PendingRow, PendingRow);

        var list = await bridge.GetListAnsweredAsync<JsonElement>(BridgeQuery.FromHuman().List("Players"), CancellationToken.None);

        Assert.Equal(2, handler.Paths.Count);
        Assert.Equal(["Appearances", "Goals"], GameBridge.Unanswered(list));
    }

    // A path the game rejected is as unanswered as a pending one: a caller must warn of the incomplete read.
    [Fact]
    public async Task Paths_the_game_rejected_are_named_as_unanswered()
    {
        var (bridge, _) = BridgeReading("""{ "count": 1, "items": [ { "values": { "Name": "X" }, "errors": { "Clauses": "no such property" } } ] }""");

        var list = await bridge.GetListAnsweredAsync<JsonElement>(BridgeQuery.FromHuman().List("Players"), CancellationToken.None);

        Assert.Equal(["Clauses"], GameBridge.Unanswered(list));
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
