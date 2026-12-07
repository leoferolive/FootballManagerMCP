using System.Runtime.CompilerServices;
using System.Text;
using FootballManager.Infrastructure.Clients;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FootballManager.Tests;

// The history client against answers the plugin gave (Fixtures/PlayerHistory: GET captures from a live game, see its README).
public class PlayerHistoryBridgeClientTests
{
    private const int Diego = 2000481549;
    private const int Other = 19360960;
    private const string DiegoPath = "Club.MainTeam.Players[UniqueId=2000481549]";
    private const string OtherPath = "Club.MainTeam.Division.TeamList[1].Players[UniqueId=19360960]";

    private readonly RouteHandler _game;
    private readonly PlayerHistoryBridgeClient _client;
    private readonly Places _places = new();

    // The answers by path; a test replaces one to change what the game says.
    private readonly Dictionary<string, string> _answers = new()
    {
        [$"base={DiegoPath}&"] = Fixture("diego-career"),
        [$"list={DiegoPath}.CareerStatsPerSeasonLeagueOnly&"] = Fixture("diego-league-seasons"),
        [$"list={DiegoPath}.CareerStatsPerSeason&"] = Fixture("diego-all-identities"),
        [$"list={DiegoPath}.CareerStatsPerSeason[0].SeasonStats&"] = Fixture("diego-entry0-competitions"),
        [$"list={DiegoPath}.CareerStatsPerSeason[2].SeasonStats&"] = Fixture("diego-entry2-competitions"),
        [$"base={OtherPath}&"] = Fixture("other-career"),
        [$"list={OtherPath}.CareerStatsPerSeasonLeagueOnly&"] = Fixture("other-league-seasons"),
    };

    static PlayerHistoryBridgeClientTests()
    {
        FootballManager.Api.Mappings.MapsterSetup.Ensure();
    }

    public PlayerHistoryBridgeClientTests()
    {
        _game = new RouteHandler(path =>
        {
            var decoded = Uri.UnescapeDataString(path);

            // Any other season's competitions: the same shape as the first one's.
            return _answers.FirstOrDefault(answer => decoded.Contains(answer.Key, StringComparison.Ordinal)).Value
                   ?? (decoded.Contains(".SeasonStats&") ? _answers[$"list={DiegoPath}.CareerStatsPerSeason[0].SeasonStats&"] : "{}");
        });

        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(_game) { BaseAddress = new Uri("http://localhost:5121") });
        var bridge = new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState());
        _client = new PlayerHistoryBridgeClient(bridge, _places);

        _places.Known = new Dictionary<int, PlayerPlace> { [Diego] = new("Human", DiegoPath), [Other] = new("Human", OtherPath) };
    }

    private List<string> Reads => _game.Paths.Select(Uri.UnescapeDataString).Where(path => path.StartsWith("/get", StringComparison.Ordinal)).ToList();

    [Fact]
    public async Task The_newest_three_years_come_with_each_club_of_a_year_and_a_season_without_matches_keeps_only_its_zero()
    {
        var report = await _client.GetHistoryAsync([Diego], seasons: 3, leagueOnly: true);

        var player = Assert.Single(report.Players);
        Assert.Equal("Diego Minete", player.Name);

        // The league has 6 entries over 4 years (2028, 2027 at 3 clubs, 2026, 2025); 3 years are 5 entries.
        Assert.Equal(4, player.SeasonsAvailable);
        Assert.Equal(["2028", "2027", "2027", "2027", "2026"], player.Seasons.Select(s => s.Year));
        Assert.Equal(["Ituano", "Ituano", "Maringá", "Vasco da Gama", "Vasco da Gama"], player.Seasons.Select(s => s.Club));

        var current = player.Seasons[0];
        Assert.Equal("Empréstimo", current.Transfer);
        Assert.Equal(13, current.League.Appearances);
        Assert.Equal(6, current.League.Goals);
        Assert.Equal(2, current.League.Assists);
        Assert.Equal(7.24, current.League.AverageRating!.Value, 2);
        Assert.Equal("Liga", current.League.Type);
        Assert.Null(current.Competitions);

        // The loan at a club he never played for: the game says "-" for every figure and the rating is null.
        var empty = player.Seasons[2];
        Assert.Equal(0, empty.League.Appearances);
        Assert.Null(empty.League.Goals);
        Assert.Null(empty.League.Assists);
        Assert.Null(empty.League.AverageRating);
        Assert.Null(empty.League.YellowCards);
        Assert.Null(empty.League.PassCompletionPercentage);

        // A season in the game's own words: no transfer text is none.
        Assert.Null(player.Seasons[3].Transfer);
    }

    [Fact]
    public async Task The_career_totals_read_a_count_sent_as_text()
    {
        var career = (await _client.GetHistoryAsync([Diego], 3, true)).Players[0].Career!;

        Assert.Equal(39, career.LeagueAppearances);
        Assert.Equal(13, career.LeagueGoals);
        Assert.Equal(4, career.LeagueAssists);
        Assert.Equal(0, career.LeagueCleanSheets);
        Assert.Equal(1, career.LeaguePlayerOfTheMatchAwards);
        Assert.Equal(62, career.Appearances);
        Assert.Equal(31, career.Goals);
        Assert.Equal(7.06, career.LeagueAverageRating!.Value, 2);
    }

    [Fact]
    public async Task League_only_reads_the_career_and_the_league_list_and_nothing_else()
    {
        await _client.GetHistoryAsync([Diego], 3, true);

        Assert.Equal(2, Reads.Count);
        Assert.Contains($"base={DiegoPath}", Reads[0], StringComparison.Ordinal);
        Assert.Contains($"list={DiegoPath}.CareerStatsPerSeasonLeagueOnly", Reads[1], StringComparison.Ordinal);
        Assert.Contains("SeasonStatLeagueOnly.AverageRating", Reads[1], StringComparison.Ordinal);
        Assert.Contains("contexts=true", Reads[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task All_competitions_add_the_lines_of_each_kept_season_read_at_its_place_in_the_other_list()
    {
        var report = await _client.GetHistoryAsync([Diego], seasons: 1, leagueOnly: false);

        var current = Assert.Single(report.Players[0].Seasons);
        Assert.Equal(["Não Oficiais", "Liga", "Taça", "Continental", "Internacional", "Global (Clube)"], current.Competitions!.Select(c => c.Type));

        var cup = current.Competitions![2];
        Assert.Equal(14, cup.Appearances);
        Assert.Equal(12, cup.Goals);
        Assert.Equal(7.36, cup.AverageRating!.Value, 2);

        var unofficial = current.Competitions![0];
        Assert.Equal(0, unofficial.Appearances);
        Assert.Null(unofficial.Goals);

        // Career, the league list, the other list's identities, then one read for the one season kept.
        Assert.Equal(4, Reads.Count);
        Assert.Contains("CareerStatsPerSeason[0].SeasonStats", Reads[3], StringComparison.Ordinal);
        Assert.Empty(report.Warnings);
    }

    [Fact]
    public async Task A_season_whose_place_in_the_other_list_holds_another_club_is_left_with_its_league_line_and_a_warning()
    {
        _answers[$"list={DiegoPath}.CareerStatsPerSeason&"] = """
            {"count":1,"items":[{"values":{"SeasonYear":"2028","Team.Name":"Another"}}]}
            """;

        var report = await _client.GetHistoryAsync([Diego], seasons: 1, leagueOnly: false);

        Assert.Null(report.Players[0].Seasons[0].Competitions);
        Assert.Contains("doesn't line up", Assert.Single(report.Warnings), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_player_of_another_club_has_years_across_two_calendar_years_counted_once_each()
    {
        var player = (await _client.GetHistoryAsync([Other], seasons: 4, leagueOnly: true)).Players[0];

        Assert.Equal(16, player.SeasonsAvailable);
        Assert.Equal(["2028", "2027", "26-27", "25-26"], player.Seasons.Select(s => s.Year));
        Assert.Equal("560m\u00A0R$", player.Seasons[0].Transfer);
        Assert.Equal(25, player.Seasons[0].League.Appearances);
        Assert.Equal(["Chapecoense", "Chapecoense", "Famalicão", "Famalicão"], player.Seasons.Select(s => s.Club));
        Assert.Contains(OtherPath, Reads[0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task More_seasons_than_the_player_has_gives_them_all()
    {
        var player = (await _client.GetHistoryAsync([Diego], seasons: 10, leagueOnly: true)).Players[0];

        Assert.Equal(4, player.SeasonsAvailable);
        Assert.Equal(6, player.Seasons.Count);
    }

    [Fact]
    public async Task A_player_the_plugin_cannot_reach_is_reported_and_not_read()
    {
        _places.Known = new Dictionary<int, PlayerPlace> { [Diego] = new("Human", DiegoPath) };

        var report = await _client.GetHistoryAsync([Diego, 7], 3, true);

        Assert.Equal([7], report.NotFound);
        Assert.Equal([Diego], report.Players.Select(p => p.PlayerId));
        // Found one at a time, each read before the next is found (a search-backed path dies when the next search retypes).
        Assert.All(_places.AskedTogether, count => Assert.Equal(1, count));
    }

    [Fact]
    public async Task A_career_the_game_hides_gives_no_seasons_and_asks_for_none()
    {
        // Built by hand: no live player hid his career in the save the fixtures come from.
        _answers[$"base={DiegoPath}&"] = """{"values":{"Name":"Hidden","CanViewCareerStats":false,"TotalCareerLeagueAppearances":0}}""";

        var player = (await _client.GetHistoryAsync([Diego], 3, true)).Players[0];

        Assert.True(player.Hidden);
        Assert.Empty(player.Seasons);
        Assert.Null(player.Career);
        Assert.Single(Reads);
    }

    // Where the plugin finds players: the ones given here.
    private sealed class Places : IPlayerPlaces
    {
        public Dictionary<int, PlayerPlace> Known { get; set; } = [];

        public List<int> AskedTogether { get; } = [];

        public Task<Dictionary<int, PlayerPlace>> PlacesOfAsync(IReadOnlyCollection<int> playerIds, CancellationToken cancellationToken = default)
        {
            AskedTogether.Add(playerIds.Count);
            return Task.FromResult(playerIds.Where(Known.ContainsKey).ToDictionary(id => id, id => Known[id]));
        }
    }

    private static string Fixture(string name)
    {
        return File.ReadAllText(Path.Combine(Path.GetDirectoryName(SourcePath())!, "Fixtures", "PlayerHistory", name + ".json"), Encoding.UTF8);
    }

    private static string SourcePath([CallerFilePath] string path = "") => path;
}
