using System.Net;
using System.Text;
using FootballManager.Application.Services;
using FootballManager.Domain.Percentiles;
using FootballManager.Domain.Players;
using FootballManager.Domain.Tactics;
using FootballManager.Infrastructure.Clients;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FootballManager.Tests;

// What the percentiles read of other teams: every team of each competition, one squad per team read like get_team's (the team as context, put back after),
// and the game's date.
public class TeamsBridgeClientTests
{
    private readonly Game _game = new();
    private readonly TeamsBridgeClient _teams;

    static TeamsBridgeClientTests()
    {
        FootballManager.Api.Mappings.MapsterSetup.Ensure();
    }

    public TeamsBridgeClientTests()
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(_game) { BaseAddress = new Uri("http://localhost:5121") });
        var bridge = new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState());
        _teams = new TeamsBridgeClient(bridge, new GameVocabulary(bridge), new DatabaseSearchBridgeClient(bridge, new SearchedRecords()));
    }

    [Fact]
    public async Task A_competition_lists_every_team_even_those_the_league_already_has()
    {
        var competitions = await _teams.GetCompetitionTeamsAsync();

        Assert.Equal(["Liga", "Copa"], competitions.Select(c => c.Name));
        Assert.Equal([1, 2], competitions[0].Teams.Select(t => t.Id));
        Assert.Equal([1, 2, 9], competitions[1].Teams.Select(t => t.Id));
        Assert.All(competitions[1].Teams, t => Assert.Equal("Copa", t.Competition));

        // The known-teams list keeps a team once, in the first competition that has it.
        Assert.Equal([1, 2, 9], (await _teams.GetTeamsAsync()).Select(t => t.Id));
    }

    [Fact]
    public async Task A_squad_is_read_with_the_team_as_context_and_the_season_numbers_then_the_own_team_is_put_back()
    {
        await _teams.GetCompetitionTeamsAsync();
        _game.Requests.Clear();

        var squad = await _teams.GetSquadAsync(2);

        // The read, then the user's own team passed back as the current one.
        Assert.Equal(2, _game.Requests.Count);
        var request = _game.Requests[0];
        Assert.Contains("list=Club.MainTeam.Division.TeamList[1].Players", request, StringComparison.Ordinal);
        Assert.Contains("PositionCombined", request, StringComparison.Ordinal);
        Assert.Contains("TackleCompleted", request, StringComparison.Ordinal);
        Assert.Contains("ref=team:Club.MainTeam.Division.TeamList[1]", request, StringComparison.Ordinal);

        // The goals (the base of goalsPer90 and goals minus xG) and the season's numbers get_team asks for are named.
        Assert.Contains("Goals", request, StringComparison.Ordinal);
        Assert.Contains("ExpectedGoalsOverperformance", request, StringComparison.Ordinal);
        Assert.Contains("ref=team:Club.MainTeam", _game.Requests[1], StringComparison.Ordinal);
        Assert.DoesNotContain("TeamList[1]", _game.Requests[1], StringComparison.Ordinal);
        Assert.DoesNotContain("Club.MainTeam.FixtureList", request, StringComparison.Ordinal);

        var player = Assert.Single(squad);
        Assert.Equal(7, player.Id);
        Assert.Equal([PitchPosition.DR], player.PositionCodes);
        Assert.Equal(1800, player.StatGroups!.Usage.Minutes);
    }

    // The cost of a candidate: what the player's club pays, the whole contract's wage and its end come with the squad (#116).
    [Fact]
    public async Task A_squad_player_comes_with_his_contract_wage_for_the_replacement_cost()
    {
        await _teams.GetCompetitionTeamsAsync();
        _game.Requests.Clear();

        var player = Assert.Single(await _teams.GetSquadAsync(2));

        Assert.Contains("ContextContractWeeklyWage", _game.Requests[0], StringComparison.Ordinal);
        Assert.Contains("FullContract.Wage", _game.Requests[0], StringComparison.Ordinal);

        // Only what the cost needs: not the contract's kind, its status text or the transfer status.
        Assert.DoesNotContain("ContractStatusWithType", _game.Requests[0], StringComparison.Ordinal);
        Assert.DoesNotContain("FullContract.ContractType", _game.Requests[0], StringComparison.Ordinal);
        Assert.DoesNotContain("TransferStatusDetails", _game.Requests[0], StringComparison.Ordinal);
        Assert.Equal(672, player.Contract!.Wage!.Amount);
        Assert.Equal("18m R$ p/m", player.Contract.Wage.Display);
        Assert.Equal(700, player.Contract.FullWage!.Amount);
        Assert.Equal("2028-12-31", player.Contract.EndDate);
        Assert.False(player.ClubWageUnanswered);
    }

    [Fact]
    public async Task A_club_wage_the_game_left_pending_is_flagged_so_it_reads_as_unknown_not_as_no_wage()
    {
        _game.WagePending = true;
        await _teams.GetCompetitionTeamsAsync();

        var player = Assert.Single(await _teams.GetSquadAsync(2));

        Assert.Null(player.Contract!.Wage);
        Assert.True(player.ClubWageUnanswered);
        Assert.True(player.ContractIncomplete);
        Assert.Equal(700, player.Contract.FullWage!.Amount);
    }

    // A club whose row came without a name (the game busy) isn't read short: that club fails, and the percentiles report it.
    [Fact]
    public async Task A_club_with_a_row_the_game_sent_without_a_name_fails_instead_of_being_read_short()
    {
        await _teams.GetCompetitionTeamsAsync();
        _game.NamelessPlayer = true;

        var exception = await Assert.ThrowsAsync<FootballManager.Application.Exceptions.GameUnavailableException>(() => _teams.GetSquadAsync(2));

        Assert.Contains("without a name", exception.Message);
        // The own team is put back all the same.
        Assert.Contains("ref=team:Club.MainTeam", _game.Requests[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_cup_teams_squad_is_read_with_the_fixture_list_sized_as_when_it_was_listed()
    {
        await _teams.GetCompetitionTeamsAsync();
        _game.Requests.Clear();

        await _teams.GetSquadAsync(9);

        var request = _game.Requests[0];
        Assert.Contains("ref=team:Club.MainTeam", _game.Requests[^1], StringComparison.Ordinal);
        Assert.DoesNotContain("FixtureList[0]", _game.Requests[^1], StringComparison.Ordinal);
        Assert.Contains("list=Club.MainTeam.FixtureList[0].Competition.TeamList[2].Players", request, StringComparison.Ordinal);
        Assert.Contains("PreviousAmount", request, StringComparison.Ordinal);
        Assert.Contains("FutureAmount", request, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_player_whose_goals_the_game_left_pending_has_no_goals_per_90_nor_goals_minus_xg()
    {
        await _teams.GetCompetitionTeamsAsync();
        _game.GoalsPending = true;

        var player = Assert.Single(await _teams.GetSquadAsync(2));

        var peer = new PeerPlayer(7, "Lateral", 2, "T2", [], null, 1800, player.StatGroups);
        var pool = new PeerPool("Liga", null, 1, [peer with { Groups = [PositionGroup.CB] }]);
        Assert.Null(PercentileMetrics.Resolve(PercentileMetrics.GoalsMinusExpectedGoalsPer90)!.Value(peer, pool));
        Assert.Null(PercentileMetrics.Resolve("goalsPer90")!.Value(peer, pool));
    }

    [Fact]
    public async Task Learning_a_league_does_not_replace_the_path_of_a_team_the_users_lists_reach()
    {
        // Team 2 is in the user's league at TeamList[1]; a foreign list holds a team with that id at another place.
        await _teams.GetCompetitionTeamsAsync();
        _teams.Learn(new PlayerPlace("game", "Search.Results[2].RowData"), "Search.Results[2].RowData.Club.MainTeam.Division.TeamList", [(2, "T2")]);
        _game.Requests.Clear();

        await _teams.GetSquadAsync(2);

        Assert.Contains("list=Club.MainTeam.Division.TeamList[1].Players", _game.Requests[0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_team_the_game_never_listed_is_refused()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _teams.GetSquadAsync(404));
    }

    [Fact]
    public async Task The_game_date_is_read_from_the_game()
    {
        Assert.Equal(new DateOnly(2026, 12, 5), await _teams.GetGameDateAsync());
    }

    private sealed class Game : HttpMessageHandler
    {
        private readonly object _lock = new();

        public List<string> Requests { get; } = [];

        public bool GoalsPending { get; set; }

        public bool NamelessPlayer { get; set; }

        public bool WagePending { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = Uri.UnescapeDataString(request.RequestUri!.PathAndQuery);

            lock (_lock)
            {
                Requests.Add(path);
            }

            string body;

            if (NamelessPlayer && path.Contains("list=Club.MainTeam.Division.TeamList[1].Players", StringComparison.Ordinal))
            {
                body = "{\"count\":1,\"items\":[{\"values\":{\"UniqueId\":7},\"pending\":[\"Name\"]}]}";
            }
            else if (GoalsPending && path.Contains("list=Club.MainTeam.Division.TeamList[1].Players", StringComparison.Ordinal))
            {
                body = "{\"count\":1,\"items\":[{\"values\":{\"UniqueId\":7,\"Name\":\"Lateral\",\"PositionCombined\":4,\"ExpectedGoals\":{\"PropertyValue\":9.0,\"Count\":20},\"Minutes\":{\"PropertyValue\":1800,\"Count\":20}},\"pending\":[\"Goals\"]}]}";
            }
            else if (WagePending && path.Contains("list=Club.MainTeam.Division.TeamList[1].Players", StringComparison.Ordinal))
            {
                body = "{\"count\":1,\"items\":[{\"values\":{\"UniqueId\":7,\"Name\":\"Lateral\",\"PositionCombined\":4,\"Minutes\":{\"PropertyValue\":1800,\"Count\":20},\"FullContract.Wage\":{\"DisplayValue\":\"20m R$ p/m\",\"SortValue\":700}},\"pending\":[\"ContextContractWeeklyWage\"]}]}";
            }
            else if (path.Contains("list=Club.MainTeam.Division.TeamList[1].Players", StringComparison.Ordinal))
            {
                body = "{\"count\":1,\"items\":[{\"values\":{\"UniqueId\":7,\"Name\":\"Lateral\",\"PositionCombined\":4,\"Minutes\":{\"PropertyValue\":1800,\"Count\":20}," +
                       "\"ContextContractWeeklyWage\":{\"DisplayValue\":\"18m R$ p/m\",\"PropertyValue\":672}," +
                       "\"FullContract.Wage\":{\"DisplayValue\":\"20m R$ p/m\",\"SortValue\":700},\"FullContract.EndDate\":\"2028-12-31\",\"FullContract.HasEndDate\":true}}]}";
            }
            else if (path.Contains("list=Club.MainTeam.Division.TeamList", StringComparison.Ordinal))
            {
                body = Teams(1, 2);
            }
            else if (path.Contains("list=Club.MainTeam.FixtureList[0].Competition.TeamList", StringComparison.Ordinal))
            {
                body = Teams(1, 2, 9);
            }
            else if (path.Contains("list=Club.MainTeam.FixtureList", StringComparison.Ordinal))
            {
                body = "{\"count\":1,\"items\":[{\"values\":{\"Competition.Name\":\"Copa\",\"Competition.IsFriendly\":false}}]}";
            }
            else if (path.Contains("Division.Name", StringComparison.Ordinal))
            {
                body = "{\"values\":{\"Club.MainTeam.Division.Name\":\"Liga\"}}";
            }
            else if (path.Contains("CurrentGameDate", StringComparison.Ordinal))
            {
                body = "{\"values\":{\"CurrentGameDate\":\"2026-12-05\"}}";
            }
            else
            {
                body = "{}";
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }

        private static string Teams(params int[] ids)
        {
            var items = string.Join(",", ids.Select(id => $"{{\"values\":{{\"UniqueId\":{id},\"Name\":\"T{id}\"}}}}"));
            return $"{{\"count\":{ids.Length},\"items\":[{items}]}}";
        }
    }
}
