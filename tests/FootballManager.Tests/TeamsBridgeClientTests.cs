using System.Net;
using System.Text;
using FootballManager.Domain.Tactics;
using FootballManager.Infrastructure.Clients;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FootballManager.Tests;

// What the percentiles read of other teams: every team of each competition, one squad per team without the team context,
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
    public async Task A_squad_is_one_read_of_the_teams_players_with_no_team_context_to_put_back()
    {
        await _teams.GetCompetitionTeamsAsync();
        _game.Requests.Clear();

        var squad = await _teams.GetSquadAsync(2);

        var request = Assert.Single(_game.Requests);
        Assert.Contains("list=Club.MainTeam.Division.TeamList[1].Players", request, StringComparison.Ordinal);
        Assert.Contains("PositionCombined", request, StringComparison.Ordinal);
        Assert.Contains("TackleCompleted", request, StringComparison.Ordinal);
        Assert.DoesNotContain("ref=", request, StringComparison.Ordinal);
        Assert.DoesNotContain("Club.MainTeam.FixtureList", request, StringComparison.Ordinal);

        var player = Assert.Single(squad);
        Assert.Equal(7, player.Id);
        Assert.Equal([PitchPosition.DR], player.PositionCodes);
        Assert.Equal(1800, player.StatGroups!.Usage.Minutes);
    }

    [Fact]
    public async Task A_cup_teams_squad_is_read_with_the_fixture_list_sized_as_when_it_was_listed()
    {
        await _teams.GetCompetitionTeamsAsync();
        _game.Requests.Clear();

        await _teams.GetSquadAsync(9);

        var request = Assert.Single(_game.Requests);
        Assert.Contains("list=Club.MainTeam.FixtureList[0].Competition.TeamList[2].Players", request, StringComparison.Ordinal);
        Assert.Contains("PreviousAmount", request, StringComparison.Ordinal);
        Assert.Contains("FutureAmount", request, StringComparison.Ordinal);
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

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = Uri.UnescapeDataString(request.RequestUri!.PathAndQuery);

            lock (_lock)
            {
                Requests.Add(path);
            }

            string body;

            if (path.Contains("list=Club.MainTeam.Division.TeamList[1].Players", StringComparison.Ordinal))
            {
                body = "{\"count\":1,\"items\":[{\"values\":{\"UniqueId\":7,\"Name\":\"Lateral\",\"PositionCombined\":4,\"Minutes\":{\"PropertyValue\":1800,\"Count\":20}}}]}";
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
