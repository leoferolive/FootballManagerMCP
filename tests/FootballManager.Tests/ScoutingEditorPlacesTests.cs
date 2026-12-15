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

    private ScoutingEditorBridgeClient ClientWithStaleFocus()
    {
        var stale = new RouteHandler(
            path => Uri.UnescapeDataString(path).Contains("RecruitmentFocusesList[UniqueId=12]", StringComparison.Ordinal)
                ? StaleError
                : Uri.UnescapeDataString(path).Contains($"list={LoanedList}&", StringComparison.Ordinal)
                    ? """{"count":1,"items":[{"values":{"UniqueId":2000100683,"Name":"Edgar Pimenta"}}]}"""
                    : """{"count":0,"items":[]}""",
            path => Uri.UnescapeDataString(path).Contains("RecruitmentFocusesList[UniqueId=12]", StringComparison.Ordinal)
                ? HttpStatusCode.BadRequest
                : HttpStatusCode.OK);

        FootballManager.Infrastructure.Mappings.MapsterSetup.Ensure();
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(stale) { BaseAddress = new Uri("http://localhost:5121") });
        var bridge = new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState());
        var scouting = Substitute.For<IScoutingGameClient>();
        scouting.GetFocusesAsync(Arg.Any<CancellationToken>()).Returns(new List<RecruitmentFocus> { new() { Id = 3, Name = "a" }, new() { Id = 12, Name = "b" } });
        var search = new DatabaseSearchBridgeClient(bridge, new SearchedRecords());
        var teams = new TeamsBridgeClient(bridge, new GameVocabulary(bridge), search);
        var ids = new GameIds(bridge, new ResolvedIdsCache(), NullLogger<GameIds>.Instance, TimeProvider.System);

        return new ScoutingEditorBridgeClient(bridge, scouting, new RemovedFocusLog(), new SearchPositions(), search, teams, new CompetitionPlaces(), ids);
    }

    [Fact]
    public async Task A_stale_recruitment_focus_is_left_out_with_a_warning_and_the_player_is_still_found()
    {
        var warnings = new List<string>();

        var places = await ((IPlayerPlaces)ClientWithStaleFocus()).PlacesOfAsync([Loaned], warnings);

        Assert.Equal($"{LoanedList}[UniqueId={Loaned}]", places[Loaned].Path);
        var warning = Assert.Single(warnings);
        Assert.Contains("focus 12 no longer exists in the game", warning);
    }

    [Fact]
    public async Task A_stale_recruitment_focus_does_not_fail_the_other_finders()
    {
        var client = ClientWithStaleFocus();

        Assert.Equal(Loaned, (await client.FindPlayerAsync(Loaned))!.Id);
        Assert.Equal(Loaned, (await client.FindPlayersAsync([Loaned]))[Loaned].Id);
        Assert.Null(await client.FindPlayerAsync(1));
    }
}
