using System.Net;
using System.Text;
using FootballManager.Infrastructure.Clients;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FootballManager.Tests;

// A scouted player's league: his club's division and its teams are read under the place he was found at, and those teams'
// squads are then read through the same place (with its contexts), since they have no list of their own to be found in.
public class PlayerLeagueBridgeClientTests
{
    private readonly Game _game = new();
    private readonly Places _places = new();
    private readonly TeamsBridgeClient _teams;
    private readonly PlayerLeagueBridgeClient _leagues;

    static PlayerLeagueBridgeClientTests()
    {
        FootballManager.Api.Mappings.MapsterSetup.Ensure();
    }

    public PlayerLeagueBridgeClientTests()
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(_game) { BaseAddress = new Uri("http://localhost:5121") });
        var bridge = new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState());
        _teams = new TeamsBridgeClient(bridge, new GameVocabulary(bridge), new DatabaseSearchBridgeClient(bridge, new SearchedRecords()));
        _leagues = new PlayerLeagueBridgeClient(bridge, _places, _teams);
    }

    private void Found(int id, PlayerPlace place)
    {
        _places.Found = new Dictionary<int, PlayerPlace> { [id] = place };
    }

    [Fact]
    public async Task A_warning_of_the_place_search_reaches_the_leagues_warnings()
    {
        Found(77, new PlayerPlace("game", "Search.Results[2].RowData"));
        _places.Reported.Add("Recruitment focus 12 no longer exists in the game: left out of the places searched for the player.");

        var league = await _leagues.GetLeagueOfPlayerAsync(77);

        Assert.Contains(league!.Warnings!, warning => warning.Contains("focus 12", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_players_league_is_his_clubs_division_with_every_team()
    {
        Found(77, new PlayerPlace("game", "Search.Results[2].RowData"));

        var league = await _leagues.GetLeagueOfPlayerAsync(77);

        Assert.NotNull(league);
        Assert.Equal("Liga Vizinha", league.Name);
        Assert.Equal(500, league.Id);
        Assert.Equal([61, 62, 63], league.Teams.Select(t => t.Id));
        Assert.All(league.Teams, t => Assert.Equal("Liga Vizinha", t.Competition));
        Assert.Contains(_game.Requests, r => r.Contains("base=Search.Results[2].RowData.Club.MainTeam.Division", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_teams_of_his_league_are_read_through_his_place_with_its_contexts()
    {
        Found(77, new PlayerPlace("game", "Search.Results[2].RowData", Contexts: [new("Type", 2L)]));
        await _leagues.GetLeagueOfPlayerAsync(77);
        _game.Requests.Clear();

        var squad = await _teams.GetSquadAsync(62);

        var request = _game.Requests.Single(r => r.Contains(".Players", StringComparison.Ordinal));
        Assert.Contains("list=Search.Results[2].RowData.Club.MainTeam.Division.TeamList[1].Players", request, StringComparison.Ordinal);
        Assert.Contains("ref=team:Search.Results[2].RowData.Club.MainTeam.Division.TeamList[1]", request, StringComparison.Ordinal);
        Assert.Contains("Type:2", request, StringComparison.Ordinal);
        Assert.Equal(9, Assert.Single(squad).Id);
    }

    [Fact]
    public async Task A_team_whose_path_no_longer_leads_to_it_fails_instead_of_being_read()
    {
        Found(77, new PlayerPlace("game", "Search.Results[2].RowData"));
        await _leagues.GetLeagueOfPlayerAsync(77);
        _game.WrongTeam = true;
        _game.Requests.Clear();

        await Assert.ThrowsAsync<FootballManager.Application.Exceptions.GameUnavailableException>(() => _teams.GetSquadAsync(62));

        Assert.DoesNotContain(_game.Requests, r => r.Contains(".Players", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_player_the_game_cant_find_has_no_league()
    {
        Assert.Null(await _leagues.GetLeagueOfPlayerAsync(77));
    }

    [Fact]
    public async Task A_free_agent_with_no_club_has_no_league()
    {
        Found(77, new PlayerPlace("Human", "Scouting.Players[0]"));
        _game.NoDivision = true;

        var thrown = await Assert.ThrowsAsync<FootballManager.Application.Exceptions.PlayerNotLocatedException>(() => _leagues.GetLeagueOfPlayerAsync(77));
        Assert.Contains("no division", thrown.Message, StringComparison.Ordinal);
    }

    // Live 2026-12-07: the recommendations were renewed between finding Almazbekov and reading his division; the game answered 400.
    [Fact]
    public async Task A_player_gone_from_the_recommendations_is_not_located_with_that_reason_not_as_a_game_failure()
    {
        Found(2000100275, new PlayerPlace("Human", "ScoutingCentreActions.Players[UniqueId=2000100275]"));
        _game.Gone = true;

        var thrown = await Assert.ThrowsAsync<FootballManager.Application.Exceptions.PlayerNotLocatedException>(() => _leagues.GetLeagueOfPlayerAsync(2000100275));

        Assert.Contains("no longer in the recommendations", thrown.Message, StringComparison.Ordinal);
    }

    // Live 2026-12-10 (#171): a player listed in the player search or the shortlist: the division read under his place there
    // answered 500 ("PersonList not sent in time"), while the game's search box holds the same player.
    [Fact]
    public async Task A_division_the_game_cant_read_at_his_place_is_read_through_the_database_search()
    {
        Found(19407427, new PlayerPlace("Human", "HumanPersonSearch.PersonList[UniqueId=19407427]"));
        _places.Database = new PlayerPlace("game", "Search.Results[2].RowData");
        _game.BrokenPath = "HumanPersonSearch";

        var league = await _leagues.GetLeagueOfPlayerAsync(19407427);

        Assert.Equal("Liga Vizinha", league!.Name);
        Assert.Contains(_game.Requests, r => r.Contains("base=Search.Results[2].RowData.Club.MainTeam.Division", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_division_that_fails_everywhere_is_not_located_with_the_games_error_not_a_500()
    {
        Found(19407427, new PlayerPlace("Human", "HumanPersonSearch.PersonList[UniqueId=19407427]"));
        _game.BrokenPath = "HumanPersonSearch";

        var thrown = await Assert.ThrowsAsync<FootballManager.Application.Exceptions.PlayerNotLocatedException>(() => _leagues.GetLeagueOfPlayerAsync(19407427));

        Assert.Contains("PersonList", thrown.Message, StringComparison.Ordinal);
        Assert.Contains("database search", thrown.Message, StringComparison.Ordinal);
    }

    // Codex review on #175: the fallback read timing out is the game being slow, not a player it couldn't place.
    [Fact]
    public async Task A_fallback_read_the_game_is_too_slow_for_is_told_as_unavailable_not_as_not_located()
    {
        Found(19407427, new PlayerPlace("Human", "HumanPersonSearch.PersonList[UniqueId=19407427]"));
        _places.Database = new PlayerPlace("game", "Search.Results[2].RowData");
        _game.BrokenPath = "HumanPersonSearch";
        _game.SlowPath = "Search.Results[2]";

        await Assert.ThrowsAsync<FootballManager.Application.Exceptions.GameUnavailableException>(() => _leagues.GetLeagueOfPlayerAsync(19407427));
    }

    [Fact]
    public async Task A_game_that_is_busy_or_slow_is_not_tried_through_the_database_search()
    {
        Found(19407427, new PlayerPlace("Human", "HumanPersonSearch.PersonList[UniqueId=19407427]"));
        _places.Database = new PlayerPlace("game", "Search.Results[2].RowData");
        _game.Slow = true;

        await Assert.ThrowsAsync<FootballManager.Application.Exceptions.GameUnavailableException>(() => _leagues.GetLeagueOfPlayerAsync(19407427));

        Assert.Equal(0, _places.DatabaseAsked);
    }

    private sealed class Places : IPlayerPlaces
    {
        public Dictionary<int, PlayerPlace> Found { get; set; } = [];

        public PlayerPlace? Database { get; set; }

        public int DatabaseAsked { get; private set; }

        public Task<PlayerPlace?> PlaceInDatabaseSearchAsync(int playerId, CancellationToken cancellationToken = default)
        {
            DatabaseAsked++;
            return Task.FromResult(Database);
        }

        // What a source reports it couldn't read (a stale recruitment focus), handed to the caller as the real one does.
        public List<string> Reported { get; } = [];

        public Task<Dictionary<int, PlayerPlace>> PlacesOfAsync(
            IReadOnlyCollection<int> playerIds, List<string> warnings, CancellationToken cancellationToken = default)
        {
            warnings.AddRange(Reported);
            return PlacesOfAsync(playerIds, cancellationToken);
        }

        public Task<Dictionary<int, PlayerPlace>> PlacesOfAsync(IReadOnlyCollection<int> playerIds, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(Found);
        }
    }

    private sealed class Game : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        public bool NoDivision { get; set; }

        public bool WrongTeam { get; set; }

        public bool Gone { get; set; }

        public string? BrokenPath { get; set; }

        public bool Slow { get; set; }

        public string? SlowPath { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = Uri.UnescapeDataString(request.RequestUri!.PathAndQuery);
            Requests.Add(path);
            string body;

            if (Slow || SlowPath is not null && path.Contains(SlowPath, StringComparison.Ordinal))
            {
                throw new TaskCanceledException("timeout", new TimeoutException());
            }

            if (BrokenPath is not null && path.Contains(BrokenPath, StringComparison.Ordinal))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)
                {
                    Content = new StringContent("System.InvalidOperationException: The game didn't send 'HumanPersonSearch.PersonList' in time (or it isn't a list).", Encoding.UTF8, "text/plain")
                });
            }

            if (Gone)
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest)
                {
                    Content = new StringContent("'ScoutingCentreActions.Players' is empty: nothing has UniqueId '2000100275'.\nat FootballManager.Plugin", Encoding.UTF8, "text/plain")
                });
            }

            if (path.Contains("base=", StringComparison.Ordinal)
                && path.Contains("TeamList[1]", StringComparison.Ordinal) && !path.Contains("list=", StringComparison.Ordinal))
            {
                body = $"{{\"values\":{{\"UniqueId\":{(WrongTeam ? 999 : 62)}}}}}";
            }
            else if (path.Contains("TeamList[1].Players", StringComparison.Ordinal))
            {
                body = "{\"count\":1,\"items\":[{\"values\":{\"UniqueId\":9,\"Name\":\"Estrangeiro\",\"PositionCombined\":4,\"Minutes\":{\"PropertyValue\":1800,\"Count\":20}}}]}";
            }
            else if (path.Contains("Division.TeamList", StringComparison.Ordinal))
            {
                body = "{\"count\":3,\"items\":[" + string.Join(",", new[] { 61, 62, 63 }.Select(id => $"{{\"values\":{{\"UniqueId\":{id},\"Name\":\"T{id}\"}}}}")) + "]}";
            }
            else if (path.Contains("base=", StringComparison.Ordinal) && path.Contains("Division", StringComparison.Ordinal))
            {
                body = NoDivision ? "{\"values\":{}}" : "{\"values\":{\"UniqueId\":500,\"Name\":\"Liga Vizinha\"}}";
            }
            else
            {
                body = "{}";
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }
}
