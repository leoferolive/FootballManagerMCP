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
                : """{"count":0,"items":[]}""",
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

        var places = await ((IPlayerPlaces)ClientWithStaleFocus(12)).PlacesOfAsync([Loaned], warnings);

        Assert.Equal($"{LoanedList}[UniqueId={Loaned}]", places[Loaned].Path);
        var warning = Assert.Single(warnings);
        Assert.Contains("focus 12 no longer exists in the game", warning);
    }

    [Fact]
    public async Task A_stale_recruitment_focus_does_not_fail_the_other_finders()
    {
        var client = ClientWithStaleFocus(12);

        Assert.Equal(Loaned, (await client.FindPlayerAsync(Loaned))!.Id);
        Assert.Equal(Loaned, (await client.FindPlayersAsync([Loaned]))[Loaned].Id);
        Assert.Null(await client.FindPlayerAsync(1));
    }

    [Fact]
    public async Task Two_stale_recruitment_focuses_give_one_warning_each_in_the_order_of_the_focuses()
    {
        var warnings = new List<string>();

        var places = await ((IPlayerPlaces)ClientWithStaleFocus(12, 7)).PlacesOfAsync([Loaned], warnings);

        Assert.True(places.ContainsKey(Loaned));
        Assert.Equal(2, warnings.Count);
        Assert.Contains("focus 12 ", warnings[0]);
        Assert.Contains("focus 7 ", warnings[1]);
    }

    [Fact]
    public async Task A_missing_item_of_a_list_that_is_not_a_focus_still_fails()
    {
        var client = ClientWithFailing(
            path => Reads(path, $"list={LoanedList}&"), HttpStatusCode.BadRequest, "No item of 'Club.PlayersOutOnLoan' has UniqueId '5'.");

        await Assert.ThrowsAsync<FootballManager.Application.Exceptions.GameUnavailableException>(
            () => ((IPlayerPlaces)client).PlacesOfAsync([Loaned], []));
    }

    [Fact]
    public async Task A_server_error_on_a_focus_list_still_fails()
    {
        var client = ClientWithFailing(
            path => Reads(path, "RecruitmentFocusesList[UniqueId=12]"), HttpStatusCode.InternalServerError, "boom", 12);

        await Assert.ThrowsAsync<FootballManager.Application.Exceptions.GameUnavailableException>(
            () => ((IPlayerPlaces)client).PlacesOfAsync([Loaned], []));
    }
}
