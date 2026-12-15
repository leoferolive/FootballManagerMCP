using System.Runtime.CompilerServices;
using System.Text;
using FootballManager.Infrastructure.Clients;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FootballManager.Tests;

// The history client against answers the plugin gave (Fixtures/PlayerHistory: GET captures from a live game, see its README).
public class PlayerHistoryBridgeClientTests
{
    private const int Hugo = 2000100411;
    private const int Other = 19360960;
    private const string HugoPath = "Club.MainTeam.Players[UniqueId=2000100411]";
    private const int Duda = 1900286;
    private const int Edgar = 2000100683;
    private const int Rui = 2000100700;
    private const string DudaPath = "Club.MainTeam.Players[UniqueId=1900286]";
    private const string EdgarPath = "Club.PlayersOutOnLoan[UniqueId=2000100683]";
    private const string RuiPath = "Club.MainTeam.Division.TeamList[10].Players[UniqueId=2000100700]";
    private const string OtherPath = "Club.MainTeam.Division.TeamList[1].Players[UniqueId=19360960]";

    private readonly RouteHandler _game;
    private readonly PlayerHistoryBridgeClient _client;
    private readonly Places _places = new();

    // The answers by path; a test replaces one to change what the game says.
    private readonly Dictionary<string, string> _answers = new()
    {
        [$"base={HugoPath}&"] = Fixture("hugo-career"),
        [$"list={HugoPath}.CareerStatsPerSeasonLeagueOnly&"] = Fixture("hugo-league-seasons"),
        [$"list={HugoPath}.CareerStatsPerSeason&"] = Fixture("hugo-all-identities"),
        [$"list={HugoPath}.CareerStatsPerSeason[0].SeasonStats&"] = Fixture("hugo-entry0-competitions"),
        [$"list={HugoPath}.CareerStatsPerSeason[2].SeasonStats&"] = Fixture("hugo-entry2-competitions"),
        [$"base={DudaPath}&"] = Fixture("duda-career"),
        [$"list={DudaPath}.CareerStatsPerSeasonLeagueOnly&"] = Fixture("duda-league-seasons"),
        [$"base={EdgarPath}&"] = Fixture("edgar-career"),
        [$"list={EdgarPath}.CareerStatsPerSeasonLeagueOnly&"] = Fixture("edgar-league-seasons"),
        [$"base={RuiPath}&"] = Fixture("hidden-career"),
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
                   ?? (decoded.Contains(".SeasonStats&") ? _answers[$"list={HugoPath}.CareerStatsPerSeason[0].SeasonStats&"] : "{}");
        });

        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(_game) { BaseAddress = new Uri("http://localhost:5121") });
        var bridge = new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState());
        _client = new PlayerHistoryBridgeClient(bridge, _places);

        _places.Known = new Dictionary<int, PlayerPlace>
        {
            [Hugo] = new("Human", HugoPath),
            [Other] = new("Human", OtherPath),
            [Duda] = new("Human", DudaPath),
            [Edgar] = new("Human", EdgarPath),
            [Rui] = new("Human", RuiPath)
        };
    }

    private List<string> Reads => _game.Paths.Select(Uri.UnescapeDataString).Where(path => path.StartsWith("/get", StringComparison.Ordinal)).ToList();

    [Fact]
    public async Task A_warning_of_the_place_search_reaches_the_report_once_for_several_players()
    {
        _places.Reported.Add("Recruitment focus 12 no longer exists in the game: left out of the places searched for the player.");

        var report = await _client.GetHistoryAsync([Hugo, Other], seasons: 3, leagueOnly: true);

        Assert.Equal(2, report.Players.Count);
        Assert.Single(report.Warnings, warning => warning.Contains("focus 12", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_newest_three_years_come_with_each_club_of_a_year_and_a_season_without_matches_keeps_only_its_zero()
    {
        var report = await _client.GetHistoryAsync([Hugo], seasons: 3, leagueOnly: true);

        var player = Assert.Single(report.Players);
        Assert.Equal("Hugo Brandt", player.Name);

        // The league has 6 entries over 4 years (2028, 2027 at 3 clubs, 2026, 2025); 3 years are 5 entries.
        Assert.Equal(4, player.SeasonsAvailable);
        Assert.Equal(["2028", "2027", "2027", "2027", "2026"], player.Seasons.Select(s => s.Year));
        Assert.Equal(["Real Vilanova", "Real Vilanova", "Maringá", "Vasco da Gama", "Vasco da Gama"], player.Seasons.Select(s => s.Club));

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
        var career = (await _client.GetHistoryAsync([Hugo], 3, true)).Players[0].Career!;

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
        await _client.GetHistoryAsync([Hugo], 3, true);

        Assert.Equal(2, Reads.Count);
        Assert.Contains($"base={HugoPath}", Reads[0], StringComparison.Ordinal);
        Assert.Contains($"list={HugoPath}.CareerStatsPerSeasonLeagueOnly", Reads[1], StringComparison.Ordinal);
        Assert.Contains("SeasonStatLeagueOnly.AverageRating", Reads[1], StringComparison.Ordinal);
        Assert.Contains("contexts=true", Reads[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task All_competitions_add_the_lines_of_each_kept_season_read_at_its_place_in_the_other_list()
    {
        var report = await _client.GetHistoryAsync([Hugo], seasons: 1, leagueOnly: false);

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
        _answers[$"list={HugoPath}.CareerStatsPerSeason&"] = """
            {"count":1,"items":[{"values":{"SeasonYear":"2028","Team.Name":"Another"}}]}
            """;

        var report = await _client.GetHistoryAsync([Hugo], seasons: 1, leagueOnly: false);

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
        var player = (await _client.GetHistoryAsync([Hugo], seasons: 10, leagueOnly: true)).Players[0];

        Assert.Equal(4, player.SeasonsAvailable);
        Assert.Equal(6, player.Seasons.Count);
    }

    [Fact]
    public async Task A_player_the_plugin_cannot_reach_is_reported_and_not_read()
    {
        _places.Known = new Dictionary<int, PlayerPlace> { [Hugo] = new("Human", HugoPath) };

        var report = await _client.GetHistoryAsync([Hugo, 7], 3, true);

        Assert.Equal([7], report.NotFound);
        Assert.Equal([Hugo], report.Players.Select(p => p.PlayerId));
        // Found one at a time, each read before the next is found (a search-backed path dies when the next search retypes).
        Assert.All(_places.AskedTogether, count => Assert.Equal(1, count));
    }

    [Fact]
    public async Task A_career_the_game_hides_gives_no_seasons_and_asks_for_none()
    {
        // Built by hand (a live one is in the test on a player nobody scouted).
        _answers[$"base={HugoPath}&"] = """{"values":{"Name":"Hidden","CanViewCareerStats":false,"TotalCareerLeagueAppearances":0}}""";

        var player = (await _client.GetHistoryAsync([Hugo], 3, true)).Players[0];

        Assert.True(player.Hidden);
        Assert.Empty(player.Seasons);
        Assert.Null(player.Career);
        Assert.Single(Reads);
    }

    // The fee as the game's number beside its text (live 27.2.0): 17695 raw is "110m\u00A0R$" (110 mil reais, about 6.2 R$ per pound).
    [Fact]
    public async Task A_paid_transfer_gives_the_fee_as_a_number_with_the_games_text_a_free_one_gives_zero_and_none_gives_nothing()
    {
        var player = (await _client.GetHistoryAsync([Duda], 8, true)).Players[0];

        // Newest first: 2028 (no transfer), 2027 (paid), 2026 (free: "Livre"), 2025 CSA (no transfer), 2025 Aymorés (free).
        Assert.Null(player.Seasons[0].TransferFee);

        var paid = player.Seasons[1].TransferFee!;
        Assert.Equal(17695m, paid.Amount);
        Assert.Equal("110m\u00A0R$", paid.Display);

        var free = player.Seasons[2].TransferFee!;
        Assert.Equal(0m, free.Amount);
        Assert.Equal("Livre", free.Display);

        Assert.Null(player.Seasons[3].TransferFee);
    }

    [Fact]
    public async Task A_loan_with_a_fee_gives_it_and_a_loan_without_one_gives_zero_while_an_entry_without_a_transfer_gives_nothing()
    {
        var player = (await _client.GetHistoryAsync([Edgar], 4, true)).Players[0];

        Assert.Equal("Edgar Pimenta", player.Name);
        Assert.Equal("Empréstimo - 33m\u00A0R$", player.Seasons[0].Transfer);
        Assert.Equal(5330m, player.Seasons[0].TransferFee!.Amount);
        Assert.Equal("Empréstimo - 33m\u00A0R$", player.Seasons[0].TransferFee!.Display);

        Assert.Null(player.Seasons[1].TransferFee);
        Assert.Equal(0m, player.Seasons[2].TransferFee!.Amount);
    }

    [Fact]
    public async Task The_fee_is_asked_for_with_the_other_properties_of_each_entry()
    {
        await _client.GetHistoryAsync([Duda], 1, true);

        Assert.Contains(Reads, path => path.Contains("CareerStatsPerSeasonLeagueOnly", StringComparison.Ordinal) && path.Contains(",Fee,", StringComparison.Ordinal));
    }

    // Captured live (27.2.0): a player of another club with ScoutingKnowledgeLevel 0 whose career the game hides sends null totals and "-".
    [Fact]
    public async Task A_career_hidden_from_a_player_nobody_scouted_is_flagged_without_numbers()
    {
        var player = (await _client.GetHistoryAsync([Rui], 3, true)).Players[0];

        Assert.True(player.Hidden);
        Assert.Equal("Rui Ferraz", player.Name);
        Assert.Empty(player.Seasons);
        Assert.Null(player.Career);
        Assert.Null(player.WeightedAverageRating);
        Assert.Single(Reads);
    }

    // The same level 0 does not hide a career the game lets the user see: the totals and seasons are real.
    [Fact]
    public async Task A_player_at_scouting_level_zero_whose_career_the_game_shows_is_read_as_usual()
    {
        var player = (await _client.GetHistoryAsync([Other], 3, true)).Players[0];

        Assert.False(player.Hidden);
        Assert.NotEmpty(player.Seasons);
        Assert.NotNull(player.Career);
    }

    // Where the plugin finds players: the ones given here.
    private sealed class Places : IPlayerPlaces
    {
        public Dictionary<int, PlayerPlace> Known { get; set; } = [];

        public List<int> AskedTogether { get; } = [];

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
