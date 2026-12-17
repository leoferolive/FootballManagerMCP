using System.Net;
using System.Text;
using FootballManager.Application.Interfaces;
using FootballManager.Domain.Scouting;
using FootballManager.Infrastructure.Clients;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FootballManager.Tests;

// Where the scouting editor finds a player: the club's players out on loan are a list of their own (the squad list leaves them out).
public class ScoutingEditorPlacesTests
{
    private const int Loaned = 2000100683;
    private const string LoanedList = "Club.PlayersOutOnLoan";

    private readonly RouteHandler _game = new(path =>
        Uri.UnescapeDataString(path).Contains($"list={LoanedList}&", StringComparison.Ordinal)
            ? """{"count":1,"items":[{"values":{"UniqueId":2000100683,"Name":"Edgar Pimenta"}}]}"""
            : """{"count":0,"items":[]}""");

    private ScoutingEditorBridgeClient Client(params int[] focusIds)
    {
        // The client adapts with the global Mapster config: without the maps registered (a run that picks this class
        // first, or alone) Mapster builds default maps and fails on TacticalPosition (#229).
        FootballManager.Infrastructure.Mappings.MapsterSetup.Ensure();
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(_game) { BaseAddress = new Uri("http://localhost:5121") });
        var bridge = new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState());
        var scouting = Substitute.For<IScoutingGameClient>();
        scouting.GetFocusesAsync(Arg.Any<CancellationToken>()).Returns(focusIds.Select(id => new RecruitmentFocus { Id = id, Name = "f" }).ToList());
        var search = new DatabaseSearchBridgeClient(bridge, new SearchedRecords());
        var teams = new TeamsBridgeClient(bridge, new GameVocabulary(bridge), search);
        var ids = new GameIds(bridge, new ResolvedIdsCache(), NullLogger<GameIds>.Instance, TimeProvider.System);

        return new ScoutingEditorBridgeClient(bridge, scouting, new RemovedFocusLog(), new SearchPositions(), search, teams, new CompetitionPlaces(), ids);
    }

    [Fact]
    public async Task Players_of_the_club_out_on_loan_are_found_by_id_for_one_player_and_for_several()
    {
        var client = Client();

        var one = await client.FindPlayerAsync(Loaned);
        Assert.Equal(Loaned, one!.Id);

        var several = await client.FindPlayersAsync([Loaned]);
        Assert.Equal("Edgar Pimenta", several[Loaned].Name);

        var place = (await client.PlacesOfAsync([Loaned]))[Loaned];
        Assert.Equal($"{LoanedList}[UniqueId={Loaned}]", place.Path);
    }

    [Fact]
    public async Task A_player_in_no_list_is_not_found()
    {
        Assert.Null(await Client().FindPlayerAsync(1));
    }

    // Live 2026-12-15 (#238): a focus the game no longer holds answered 400 and failed every player read.
    private const string StaleError = "No item of 'ScoutingInfo.RecruitmentFocusesList' has UniqueId '12'.";

    private static bool Reads(string path, string list)
    {
        return Uri.UnescapeDataString(path).Contains(list, StringComparison.Ordinal);
    }

    // The game answers 'failing' paths with this status and message, and every other as RouteHandler above (the loaned player).
    private ScoutingEditorBridgeClient ClientWithFailing(
        Func<string, bool> failing, HttpStatusCode failure, string message, params int[] focusIds)
    {
        var handler = new RouteHandler(
            path => failing(path) ? message : Reads(path, $"list={LoanedList}&")
                ? """{"count":1,"items":[{"values":{"UniqueId":2000100683,"Name":"Edgar Pimenta"}}]}"""
                : Reads(path, Elsewhere) ? Row(Scouted) : """{"count":0,"items":[]}""",
            path => failing(path) ? failure : HttpStatusCode.OK);

        FootballManager.Infrastructure.Mappings.MapsterSetup.Ensure();
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(handler) { BaseAddress = new Uri("http://localhost:5121") });
        var bridge = new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState());
        var scouting = Substitute.For<IScoutingGameClient>();
        scouting.GetFocusesAsync(Arg.Any<CancellationToken>())
            .Returns(focusIds.Select(id => new RecruitmentFocus { Id = id, Name = $"f{id}" }).ToList());
        var search = new DatabaseSearchBridgeClient(bridge, new SearchedRecords());
        var teams = new TeamsBridgeClient(bridge, new GameVocabulary(bridge), search);
        var ids = new GameIds(bridge, new ResolvedIdsCache(), NullLogger<GameIds>.Instance, TimeProvider.System);

        return new ScoutingEditorBridgeClient(bridge, scouting, new RemovedFocusLog(), new SearchPositions(), search, teams, new CompetitionPlaces(), ids);
    }

    private ScoutingEditorBridgeClient ClientWithStaleFocus(params int[] stale)
    {
        return ClientWithFailing(
            path => stale.Any(id => Reads(path, $"RecruitmentFocusesList[UniqueId={id}]")),
            HttpStatusCode.BadRequest,
            StaleError,
            [3, .. stale]);
    }

    [Fact]
    public async Task A_stale_recruitment_focus_is_left_out_with_a_warning_and_the_player_is_still_found()
    {
        var warnings = new List<string>();

        var places = await ((IPlayerPlaces)ClientWithStaleFocus(12)).PlacesOfAsync([Scouted], warnings);

        Assert.Equal($"ScoutingCentreActions.Players[UniqueId={Scouted}]", places[Scouted].Path);
        var warning = Assert.Single(warnings);
        Assert.Contains("focus 12 no longer exists in the game", warning);
    }

    [Fact]
    public async Task A_stale_recruitment_focus_does_not_fail_the_other_finders()
    {
        var client = ClientWithStaleFocus(12);

        Assert.Equal(Scouted, (await client.FindPlayerAsync(Scouted))!.Id);
        Assert.Equal(Scouted, (await client.FindPlayersAsync([Scouted]))[Scouted].Id);
        Assert.Null(await client.FindPlayerAsync(1));
    }

    [Fact]
    public async Task Two_stale_recruitment_focuses_give_one_warning_each_in_the_order_of_the_focuses()
    {
        var warnings = new List<string>();

        var places = await ((IPlayerPlaces)ClientWithStaleFocus(12, 7)).PlacesOfAsync([Scouted], warnings);

        Assert.True(places.ContainsKey(Scouted));
        Assert.Equal(2, warnings.Count);
        Assert.Contains("focus 12 ", warnings[0]);
        Assert.Contains("focus 7 ", warnings[1]);
    }

    [Fact]
    public async Task A_missing_item_of_a_list_that_is_not_a_focus_still_fails()
    {
        var client = ClientWithFailing(
            path => Reads(path, $"list={LoanedList}&"), HttpStatusCode.BadRequest, "No item of 'Club.PlayersOutOnLoan' has UniqueId '5'.");

        // The game's 400 reaches the caller as "no such item", not as an unavailable game.
        await Assert.ThrowsAsync<FootballManager.Application.Exceptions.GameItemNotFoundException>(
            () => ((IPlayerPlaces)client).PlacesOfAsync([Loaned], []));
    }

    [Fact]
    public async Task A_server_error_on_a_focus_list_still_fails()
    {
        var client = ClientWithFailing(
            path => Reads(path, "RecruitmentFocusesList[UniqueId=12]"), HttpStatusCode.InternalServerError, "boom", 12);

        await Assert.ThrowsAsync<FootballManager.Application.Exceptions.GameUnavailableException>(
            () => ((IPlayerPlaces)client).PlacesOfAsync([Scouted], []));
    }

    // Live 2026-12-15 (#242): with ten focuses the 30 focus-pool lists were read together and some didn't answer in time.
    private const string TimeoutMessage = "The game didn't send 'RecommendedPlayerPool' in time (or it isn't a list)";
    private const string SquadList = "list=Club.MainTeam.Players&";
    private const string Elsewhere = "list=ScoutingCentreActions.Players&";
    private const int Squad = 19340030;
    private const int Scouted = 777;

    private static string Row(int id)
    {
        return "{\"count\":1,\"items\":[{\"values\":{\"UniqueId\":" + id + ",\"Name\":\"p" + id + "\"}}]}";
    }

    // A game whose squad holds Squad and whose recommendations hold Scouted; paths 'failing' answer 500 with a timeout.
    private (ScoutingEditorBridgeClient Client, RouteHandler Game) TimeoutClient(Func<string, bool> failing, params int[] focusIds)
    {
        var handler = new RouteHandler(
            path => failing(path) ? TimeoutMessage
                : Reads(path, SquadList) ? Row(Squad)
                : Reads(path, Elsewhere) ? Row(Scouted)
                : """{"count":0,"items":[]}""",
            path => failing(path) ? HttpStatusCode.InternalServerError : HttpStatusCode.OK);

        return (ClientOver(handler, focusIds), handler);
    }

    private static ScoutingEditorBridgeClient ClientOver(HttpMessageHandler handler, int[] focusIds)
    {
        FootballManager.Infrastructure.Mappings.MapsterSetup.Ensure();
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(handler) { BaseAddress = new Uri("http://localhost:5121") });
        var bridge = new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState());
        var scouting = Substitute.For<IScoutingGameClient>();
        scouting.GetFocusesAsync(Arg.Any<CancellationToken>())
            .Returns(focusIds.Select(id => new RecruitmentFocus { Id = id, Name = $"f{id}" }).ToList());
        var search = new DatabaseSearchBridgeClient(bridge, new SearchedRecords());
        var teams = new TeamsBridgeClient(bridge, new GameVocabulary(bridge), search);
        var ids = new GameIds(bridge, new ResolvedIdsCache(), NullLogger<GameIds>.Instance, TimeProvider.System);

        return new ScoutingEditorBridgeClient(bridge, scouting, new RemovedFocusLog(), new SearchPositions(), search, teams, new CompetitionPlaces(), ids);
    }

    [Fact]
    public async Task A_squad_player_is_found_without_reading_any_focus_list_even_when_they_time_out()
    {
        var (client, game) = TimeoutClient(path => Reads(path, "RecruitmentFocusesList"), 1, 2, 3);

        Assert.Equal(Squad, (await client.FindPlayerAsync(Squad))!.Id);
        Assert.Equal(Squad, (await client.FindPlayersAsync([Squad]))[Squad].Id);
        Assert.Equal($"Club.MainTeam.Players[UniqueId={Squad}]", (await client.PlacesOfAsync([Squad]))[Squad].Path);
        Assert.DoesNotContain(game.Paths, path => Reads(path, "RecruitmentFocusesList") || Reads(path, Elsewhere));
    }

    [Fact]
    public async Task A_timed_out_focus_pool_is_a_warning_and_a_player_in_a_later_list_is_found()
    {
        var (client, _) = TimeoutClient(path => Reads(path, "RecruitmentFocusesList[UniqueId=2].RecommendedPlayerPool"), 1, 2);
        var warnings = new List<string>();

        var places = await ((IPlayerPlaces)client).PlacesOfAsync([Scouted], warnings);

        Assert.Equal("ScoutingCentreActions.Players[UniqueId=777]", places[Scouted].Path);
        var warning = Assert.Single(warnings);
        Assert.Contains("RecruitmentFocusesList[UniqueId=2].RecommendedPlayerPool", warning);
        Assert.Contains("unknown", warning);
    }

    [Fact]
    public async Task An_id_in_no_list_while_a_list_timed_out_is_a_retryable_error_not_not_found()
    {
        var (client, _) = TimeoutClient(path => Reads(path, "RecruitmentFocusesList[UniqueId=2].NearMissPlayerPool"), 1, 2);

        var many = await Assert.ThrowsAsync<FootballManager.Application.Exceptions.GameUnavailableException>(
            () => client.FindPlayersAsync([Squad, 5]));
        Assert.Contains("Try again", many.Message);

        await Assert.ThrowsAsync<FootballManager.Application.Exceptions.GameUnavailableException>(() => client.FindPlayerAsync(5));
    }

    [Fact]
    public async Task An_id_in_no_list_when_every_list_answered_is_still_not_found()
    {
        var (client, _) = TimeoutClient(_ => false, 1, 2);

        Assert.Empty(await client.FindPlayersAsync([5]));
        Assert.Null(await client.FindPlayerAsync(5));
    }

    [Fact]
    public async Task A_row_whose_id_the_game_left_pending_is_not_read_as_an_empty_squad()
    {
        var handler = new RouteHandler(path => Reads(path, SquadList)
            ? """{"count":1,"items":[{"values":{},"pending":["UniqueId"]}]}"""
            : """{"count":0,"items":[]}""");
        var client = ClientOver(handler, []);

        await Assert.ThrowsAsync<FootballManager.Application.Exceptions.GameUnavailableException>(() => client.FindPlayersAsync([Squad]));
    }

    [Fact]
    public async Task At_most_four_lists_are_read_at_once()
    {
        var game = new CountingHandler();
        var client = ClientOver(game, [1, 2, 3, 4, 5, 6, 7, 8, 9, 10]);

        Assert.Empty(await client.FindPlayersAsync([5]));
        Assert.InRange(game.MostAtOnce, 2, ScoutingEditorBridgeClient.MaxListReads);
    }

    // Live 2026-12-15: the squad answered while the players out on loan failed.
    private ScoutingEditorBridgeClient LoanTimeoutClient(params int[] focusIds)
    {
        return TimeoutClient(path => Reads(path, $"list={LoanedList}&"), focusIds).Client;
    }

    [Fact]
    public async Task A_squad_hit_survives_the_players_out_on_loan_timing_out()
    {
        var client = LoanTimeoutClient();

        Assert.Equal(Squad, (await client.FindPlayerAsync(Squad))!.Id);
        Assert.Equal(Squad, (await client.FindPlayersAsync([Squad]))[Squad].Id);
        Assert.Equal($"Club.MainTeam.Players[UniqueId={Squad}]", (await client.PlacesOfAsync([Squad]))[Squad].Path);
    }

    [Fact]
    public async Task A_missing_id_while_the_players_out_on_loan_timed_out_is_retryable_not_not_found()
    {
        var client = LoanTimeoutClient();

        await Assert.ThrowsAsync<FootballManager.Application.Exceptions.GameUnavailableException>(() => client.FindPlayerAsync(5));
        await Assert.ThrowsAsync<FootballManager.Application.Exceptions.GameUnavailableException>(() => client.FindPlayersAsync([Squad, 5]));
    }

    [Fact]
    public async Task The_clients_own_timeout_is_not_tolerated_as_a_list_that_did_not_send_in_time()
    {
        var client = ClientWithFailing(
            path => Reads(path, "RecruitmentFocusesList[UniqueId=2]"), HttpStatusCode.InternalServerError,
            "The game didn't answer in time (it may be busy processing).", 2);

        await Assert.ThrowsAsync<FootballManager.Application.Exceptions.GameUnavailableException>(
            () => ((IPlayerPlaces)client).PlacesOfAsync([Scouted], []));
    }

    [Fact]
    public async Task A_pending_id_blocks_not_found_and_warns_in_its_own_words_while_a_rejected_id_only_warns()
    {
        var pending = ClientOver(new RouteHandler(path => Reads(path, Elsewhere)
            ? """{"count":1,"items":[{"values":{},"pending":["UniqueId"]}]}"""
            : """{"count":0,"items":[]}"""), []);
        var rejected = ClientOver(new RouteHandler(path => Reads(path, Elsewhere)
            ? """{"count":1,"items":[{"values":{},"errors":{"UniqueId":"no"}}]}"""
            : """{"count":0,"items":[]}"""), []);
        var warnings = new List<string>();

        await Assert.ThrowsAsync<FootballManager.Application.Exceptions.GameUnavailableException>(
            () => ((IPlayerPlaces)pending).PlacesOfAsync([5], warnings));
        Assert.Contains("still pending", Assert.Single(warnings));

        warnings.Clear();
        Assert.Empty(await ((IPlayerPlaces)rejected).PlacesOfAsync([5], warnings));
        Assert.Contains("rejected", Assert.Single(warnings));
    }

    [Fact]
    public async Task The_same_list_twice_in_one_call_warns_once()
    {
        var (client, _) = TimeoutClient(path => Reads(path, "RecruitmentFocusesList[UniqueId=2].RecommendedPlayerPool"), 2, 2);
        var warnings = new List<string>();

        await ((IPlayerPlaces)client).PlacesOfAsync([Scouted], warnings);

        Assert.Single(warnings);
    }

    [Fact]
    public async Task Cancelling_while_lists_wait_for_a_read_slot_cancels_and_leaves_the_client_usable()
    {
        var client = ClientOver(new CountingHandler(), [1, 2, 3, 4, 5, 6, 7, 8, 9, 10]);
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(40));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.FindPlayersAsync([5], cancel.Token));

        Assert.Empty(await client.FindPlayersAsync([5]));
    }

    [Fact]
    public async Task An_answer_that_is_not_json_is_a_game_unavailable_error()
    {
        var client = ClientOver(new RouteHandler(_ => "<html>busy</html>"), []);

        await Assert.ThrowsAsync<FootballManager.Application.Exceptions.GameUnavailableException>(() => client.FindPlayersAsync([5]));
    }

    // Codex on #243: a list timeout while the Continue state says the game is busy is the bridge's busy failure (its message
    // keeps the plugin's "didn't send ... in time"), not a slow list: it propagates, and isn't a warning.
    [Fact]
    public async Task A_list_timeout_while_the_game_is_busy_propagates_and_is_not_a_tolerated_warning()
    {
        var handler = new RouteHandler(
            path => path.StartsWith("/get?root=continue", StringComparison.Ordinal) ? """{"values":{"State":"Processing"}}"""
                : Reads(path, "RecruitmentFocusesList[UniqueId=2].RecommendedPlayerPool") ? TimeoutMessage
                : Reads(path, Elsewhere) ? Row(Scouted)
                : """{"count":0,"items":[]}""",
            path => Reads(path, "RecruitmentFocusesList[UniqueId=2].RecommendedPlayerPool") ? HttpStatusCode.InternalServerError : HttpStatusCode.OK);
        var client = ClientOver(handler, [1, 2]);
        var warnings = new List<string>();

        var error = await Assert.ThrowsAsync<FootballManager.Application.Exceptions.GameUnavailableException>(
            () => ((IPlayerPlaces)client).PlacesOfAsync([Scouted], warnings));

        Assert.StartsWith("The game is busy (Processing)", error.Message);
        Assert.Empty(warnings);
    }

    // Codex on #243: a read that fails (not a tolerated timeout) must stop the queued ones, not let them run wave after wave.
    [Fact]
    public async Task A_failed_list_read_stops_the_queued_reads_and_its_failure_is_the_answer()
    {
        var game = new FailingFirstHandler("RecruitmentFocusesList[UniqueId=1]");
        var client = ClientOver(game, [1, 2, 3, 4, 5, 6, 7, 8, 9, 10]);

        var error = await Assert.ThrowsAsync<FootballManager.Application.Exceptions.GameUnavailableException>(
            () => ((IPlayerPlaces)client).PlacesOfAsync([Scouted], []));

        Assert.Contains("boom", error.Message);
        Assert.InRange(game.ReadsAfterFailure, 0, ScoutingEditorBridgeClient.MaxListReads);
    }

    // Lists through the failing path answer 500 at once; the others answer empty after a pause that honours cancellation.
    // Counts the reads started once the game has failed one.
    private sealed class FailingFirstHandler(string failing) : HttpMessageHandler
    {
        private int _failed;
        private int _readsAfterFailure;
        public int ReadsAfterFailure => _readsAfterFailure;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = Uri.UnescapeDataString(request.RequestUri!.PathAndQuery);

            if (path.Contains("root=continue", StringComparison.Ordinal))
            {
                // The bridge asks the Continue state after a failed read: answered at once, with no state.
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"values":{}}""", Encoding.UTF8, "application/json")
                };
            }

            if (Volatile.Read(ref _failed) == 1)
            {
                Interlocked.Increment(ref _readsAfterFailure);
            }

            if (path.Contains(failing, StringComparison.Ordinal))
            {
                Interlocked.Exchange(ref _failed, 1);
                return new HttpResponseMessage(HttpStatusCode.InternalServerError)
                {
                    Content = new StringContent("boom", Encoding.UTF8, "application/json")
                };
            }

            await Task.Delay(100, cancellationToken);

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"count":0,"items":[]}""", Encoding.UTF8, "application/json")
            };
        }
    }

    // Answers every list empty after a pause, counting the reads in flight together.
    private sealed class CountingHandler : HttpMessageHandler
    {
        private int _now;
        public int MostAtOnce { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var now = Interlocked.Increment(ref _now);

            lock (this)
            {
                MostAtOnce = Math.Max(MostAtOnce, now);
            }

            await Task.Delay(30, cancellationToken);
            Interlocked.Decrement(ref _now);

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"count":0,"items":[]}""", Encoding.UTF8, "application/json")
            };
        }
    }
}
