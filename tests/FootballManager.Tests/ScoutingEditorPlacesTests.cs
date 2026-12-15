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

    private ScoutingEditorBridgeClient Client()
    {
        // The client adapts with the global Mapster config: without the maps registered (a run that picks this class
        // first, or alone) Mapster builds default maps and fails on TacticalPosition (#229).
        FootballManager.Infrastructure.Mappings.MapsterSetup.Ensure();
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(_game) { BaseAddress = new Uri("http://localhost:5121") });
        var bridge = new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState());
        var scouting = Substitute.For<IScoutingGameClient>();
        scouting.GetFocusesAsync(Arg.Any<CancellationToken>()).Returns(new List<RecruitmentFocus>());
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
}
