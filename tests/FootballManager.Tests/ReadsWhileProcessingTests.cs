using System.Net;
using System.Text;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Application.Services;
using FootballManager.Domain.Players;
using FootballManager.Infrastructure.Clients;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FootballManager.Tests;

// While the game processes (Continue in "Processing"), a squad read can answer 200 with rows that carry nothing, or fail
// with a 500 because a list wasn't sent in time. Neither may look like data: the read fails with a message to ask again
// when the game is idle.
public class ReadsWhileProcessingTests
{
    static ReadsWhileProcessingTests()
    {
        FootballManager.Infrastructure.Mappings.MapsterSetup.Ensure();
    }

    private const string Named = """{"UniqueId":1,"Name":"Abel"}""";
    private const string Empty = "{}";

    [Fact]
    public async Task Rows_without_name_or_id_while_the_game_processes_fail_with_a_message_to_ask_again_when_idle()
    {
        var plugin = new FakeGame(squad: [Empty, Empty, Empty], continueState: "Processing");

        var exception = await Assert.ThrowsAsync<GameUnavailableException>(() => Client(plugin).GetSquadAsync([], false, false, [], true, CancellationToken.None));

        Assert.Contains("Processing", exception.Message);
        Assert.Contains("idle", exception.Message);
        Assert.Equal(1, plugin.ContinueReads);
    }

    [Fact]
    public async Task Mostly_empty_rows_fail_even_when_the_game_says_it_is_not_busy()
    {
        var plugin = new FakeGame(squad: [Named, Empty, Empty], continueState: "CanContinue");

        var exception = await Assert.ThrowsAsync<GameUnavailableException>(() => Client(plugin).GetSquadAsync([], false, false, [], false, CancellationToken.None));

        Assert.Contains("2 of 3", exception.Message);
        Assert.Contains("without a name", exception.Message);
    }

    [Fact]
    public async Task A_few_empty_rows_are_left_out_with_a_warning_and_the_rest_is_kept()
    {
        var plugin = new FakeGame(squad: [Named, """{"UniqueId":2,"Name":"Bruno"}""", """{"UniqueId":3,"Name":"Caio"}""", Empty], continueState: "CanContinue");

        var squad = await Client(plugin).GetSquadAsync([], false, false, [], false, CancellationToken.None);

        Assert.Equal(["Abel", "Bruno", "Caio"], squad.Players.Select(p => p.Name));
        Assert.Contains("1 player(s) without a name or id", Assert.Single(squad.Warnings!));
    }

    // Seen live: the rows had their UniqueId but no Name, and an empty contract.
    private const string IdOnly = """{"UniqueId":7}""";

    [Fact]
    public async Task Rows_with_an_id_but_no_name_while_the_game_processes_fail_as_busy()
    {
        var plugin = new FakeGame(squad: [IdOnly], continueState: "Processing");

        var exception = await Assert.ThrowsAsync<GameUnavailableException>(() => Client(plugin).GetSquadAsync([], false, false, [], true, CancellationToken.None));

        Assert.Contains("busy (Processing)", exception.Message);
        Assert.Contains("1 of 1", exception.Message);
        Assert.Contains("timeoutMs=3000", plugin.Paths.Last(p => p.StartsWith("/get?root=continue")));
    }

    [Fact]
    public async Task A_player_with_an_id_but_no_name_while_the_game_is_not_busy_is_kept_under_his_id_with_a_warning()
    {
        var plugin = new FakeGame(squad: [Named, """{"UniqueId":2,"Name":"Bruno"}""", """{"UniqueId":3,"Name":"Caio"}""", IdOnly, Empty], continueState: "CanContinue");

        var squad = await Client(plugin).GetSquadAsync([], false, false, [], false, CancellationToken.None);

        Assert.Equal(["Abel", "Bruno", "Caio", "player 7"], squad.Players.Select(p => p.Name));
        Assert.Equal(7, squad.Players[^1].Id);
        Assert.Equal(2, squad.Warnings!.Count);
        Assert.Contains("name of player 7", squad.Warnings[0]);
        Assert.Contains("1 player(s) without a name or id", squad.Warnings[1]);
    }

    [Fact]
    public async Task A_name_listed_as_unanswered_counts_as_missing_even_when_a_value_arrived()
    {
        var plugin = new FakeGame(squad: ["""{"UniqueId":1,"Name":"Abel"}"""], continueState: "Processing", pending: ["Name"]);

        var exception = await Assert.ThrowsAsync<GameUnavailableException>(() => Client(plugin).GetSquadAsync([], false, false, [], false, CancellationToken.None));

        Assert.Contains("busy (Processing)", exception.Message);
    }

    [Fact]
    public async Task A_busy_plugin_error_says_what_the_game_said_and_a_write_check_adds_that_nothing_was_written()
    {
        var handler = new RouteHandler(
            path => path.StartsWith("/get?root=continue") ? """{"values":{"State":"Processing"}}""" : "The game didn't send it.",
            path => path.StartsWith("/get?root=continue") ? HttpStatusCode.OK : HttpStatusCode.InternalServerError);

        var exception = await Assert.ThrowsAsync<GameUnavailableException>(
            () => Bridge(handler).WriteAsync<System.Text.Json.JsonElement>("/set?path=X&confirm=true", CancellationToken.None));

        Assert.Contains("Nothing was written.", exception.Message);
        Assert.Contains("(the game said: The game didn't send it.)", exception.Message);
    }

    [Fact]
    public async Task A_failed_write_and_a_failed_team_restore_never_ask_for_the_continue_state()
    {
        var restore = new RouteHandler(_ => "boom", _ => HttpStatusCode.InternalServerError);
        var write = new RouteHandler(
            path => path.StartsWith("/write-check") ? """{"allowed":true,"date":"2028-07-11"}""" : "boom",
            path => path.StartsWith("/write-check") ? HttpStatusCode.OK : HttpStatusCode.InternalServerError);

        // The write itself (after its /write-check allowed it) fails, and so does the restore read: neither probes.
        await Assert.ThrowsAsync<GameUnavailableException>(() => Bridge(write).WriteAsync<System.Text.Json.JsonElement>("/set?path=X&confirm=true", CancellationToken.None));
        await Assert.ThrowsAsync<GameUnavailableException>(() => OwnTeam.RestoreAsync(Bridge(restore)));

        Assert.DoesNotContain(write.Paths, p => p.StartsWith("/get?root=continue"));
        Assert.DoesNotContain(restore.Paths, p => p.StartsWith("/get?root=continue"));
    }

    private static GameBridge Bridge(HttpMessageHandler handler)
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(handler) { BaseAddress = new Uri("http://localhost:5121") });

        return new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState());
    }

    [Fact]
    public async Task A_healthy_read_never_asks_the_game_for_its_state()
    {
        var plugin = new FakeGame(squad: [Named], continueState: "CanContinue");

        var squad = await Client(plugin).GetSquadAsync([], false, false, [], false, CancellationToken.None);

        Assert.Single(squad.Players);
        Assert.Null(squad.Warnings);
        Assert.Equal(0, plugin.ContinueReads);
    }

    [Fact]
    public async Task A_server_error_of_the_game_while_it_processes_says_it_is_busy_instead_of_a_bare_500()
    {
        var plugin = new FakeGame(squadStatus: HttpStatusCode.InternalServerError, squadBody: "The game didn't send 'Team.Players' in time (or it isn't a list).", continueState: "Processing");

        var exception = await Assert.ThrowsAsync<GameUnavailableException>(() => Client(plugin).GetSquadAsync([], false, false, [], false, CancellationToken.None));

        Assert.Contains("busy (Processing)", exception.Message);
        Assert.DoesNotContain("500", exception.Message);
    }

    [Fact]
    public async Task A_server_error_while_the_game_is_idle_keeps_the_games_own_reason()
    {
        var plugin = new FakeGame(squadStatus: HttpStatusCode.InternalServerError, squadBody: "Something broke.", continueState: "CanContinue");

        var exception = await Assert.ThrowsAsync<GameUnavailableException>(() => Client(plugin).GetSquadAsync([], false, false, [], false, CancellationToken.None));

        Assert.Contains("(500): Something broke.", exception.Message);
    }

    [Fact]
    public async Task A_timed_out_read_checks_the_game_state_and_says_it_is_busy()
    {
        var plugin = new FakeGame(squadTimesOut: true, continueState: "Saving");

        var exception = await Assert.ThrowsAsync<GameUnavailableException>(() => Client(plugin).GetSquadAsync([], false, false, [], false, CancellationToken.None));

        Assert.Contains("busy (Saving)", exception.Message);
    }

    [Fact]
    public async Task A_timed_out_read_when_the_state_cannot_be_read_keeps_the_generic_message()
    {
        var plugin = new FakeGame(squadTimesOut: true, continueState: null);

        var exception = await Assert.ThrowsAsync<GameUnavailableException>(() => Client(plugin).GetSquadAsync([], false, false, [], false, CancellationToken.None));

        Assert.Contains("didn't answer in time", exception.Message);
    }

    [Fact]
    public async Task The_service_turns_the_failure_into_a_game_unavailable_error_for_the_503()
    {
        var game = Substitute.For<ISquadGameClient>();
        game.GetSquadAsync(default!, default, default, default!, default, default)
            .ReturnsForAnyArgs<Task<Squad>>(_ => throw new GameUnavailableException("The game is busy (Processing): ask again when it is idle."));

        var result = await new SquadService(game).GetSquadAsync();

        Assert.True(result.HasError<GameUnavailableError>(out var errors));
        Assert.Contains("idle", errors.First().Message);
    }

    [Fact]
    public async Task Warnings_never_carry_an_empty_name()
    {
        var game = Substitute.For<ISquadGameClient>();
        game.GetSquadAsync(default!, default, default, default!, default, default).ReturnsForAnyArgs(_ => new Squad
        {
            TeamName = "Real Vilanova",
            Players = [new Player { Id = 7, Name = "", ContractIncomplete = true }, new Player { Id = 8, Name = "Abel", ContractIncomplete = true }]
        });

        var squad = (await new SquadService(game).GetSquadAsync(includeContracts: true)).Value;

        var warning = Assert.Single(squad.Warnings!);
        Assert.Contains("player 7, Abel", warning);
        Assert.DoesNotContain("for ,", warning);
    }

    private static SquadBridgeClient Client(FakeGame plugin)
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(plugin) { BaseAddress = new Uri("http://localhost:5121") });
        var bridge = new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState());
        return new SquadBridgeClient(bridge, new GameVocabulary(bridge));
    }

    private static string Rows(string[] rows, string[]? pending)
    {
        var items = rows.Select(row => "{\"source\":{\"$ref\":\"Person\",\"index\":1},\"values\":" + row
            + (pending is null ? "" : ",\"pending\":[" + string.Join(',', pending.Select(p => "\"" + p + "\"")) + "]") + "}");

        return "{\"count\":" + rows.Length + ",\"items\":[" + string.Join(',', items) + "]}";
    }

    // The plugin: a squad of the given rows (or an error, or no answer), and the Continue button's state.
    private sealed class FakeGame(
        string[]? squad = null, HttpStatusCode squadStatus = HttpStatusCode.OK, string squadBody = "", bool squadTimesOut = false,
        string? continueState = "CanContinue", string[]? pending = null) : HttpMessageHandler
    {
        public int ContinueReads { get; private set; }

        public List<string> Paths { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.PathAndQuery;
            Paths.Add(path);
            var status = HttpStatusCode.OK;
            string body;

            if (path.StartsWith("/squad"))
            {
                if (squadTimesOut)
                {
                    throw new TaskCanceledException("The request timed out.");
                }

                status = squadStatus;
                body = squadBody.Length > 0 ? squadBody : Rows(squad!, pending);
            }
            else if (path.StartsWith("/get?root=continue"))
            {
                ContinueReads++;
                status = continueState is null ? HttpStatusCode.GatewayTimeout : HttpStatusCode.OK;
                body = "{\"values\":{\"State\":\"" + continueState + "\"}}";
            }
            else
            {
                body = path.StartsWith("/enums") ? "{}" : """{"values":{"TeamName":"Real Vilanova"}}""";
            }

            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }
}
