using System.Runtime.CompilerServices;
using System.Text.Json;
using FluentResults;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Application.Services;
using FootballManager.Domain.Common;
using FootballManager.Domain.FunctionScores;
using FootballManager.Domain.Players;
using FootballManager.Domain.Scouting;
using FootballManager.Domain.Tactics;
using FootballManager.Domain.Teams;
using NSubstitute;

namespace FootballManager.Tests;

// get_function_scores: a profile given by the caller scored against a pool. Synthetic players only; the game's clients are fakes.
public class FunctionScoresServiceTests
{
    private const string Tackles = "tacklesCompletedPer90";
    private const string Lost = "possessionLostPer90";
    private const string Interceptions = "interceptionsPer90";
    private const string Blocks = "blocksPer90";

    private readonly ITeamsGameClient _game = Substitute.For<ITeamsGameClient>();
    private readonly IPlayerLeagueGameClient _leagues = Substitute.For<IPlayerLeagueGameClient>();
    private readonly ISquadService _squad = Substitute.For<ISquadService>();
    private readonly IScoutingService _scouting = Substitute.For<IScoutingService>();
    private readonly Dictionary<int, List<Player>> _clubs = [];
    private readonly FunctionScoresService _service;

    public FunctionScoresServiceTests()
    {
        var percentiles = new PercentilesService(_game, _leagues, new PeerPoolCache(), _squad);
        _service = new FunctionScoresService(percentiles, _squad, _scouting);
        _game.GetCompetitionTeamsAsync(Arg.Any<CancellationToken>()).Returns(
        [
            new CompetitionTeams("Liga", [new KnownTeam(1, "Alfa", "Liga"), new KnownTeam(2, "Beta", "Liga")]),
            new CompetitionTeams("Copa", [new KnownTeam(1, "Alfa", "Copa"), new KnownTeam(2, "Beta", "Copa")])
        ]);
        _game.GetGameDateAsync(Arg.Any<CancellationToken>()).Returns(new DateOnly(2026, 10, 1));
        _game.GetSquadAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(call => _clubs.GetValueOrDefault(call.Arg<int>()) ?? []);
    }

    // ---- fixtures

    private static PlayerSeasonDetail Detail(int minutes, params (string Stat, double Value)[] stats)
    {
        var detail = new PlayerSeasonDetail { Usage = new PlayerUsage { Minutes = minutes, Appearances = minutes / 90, Detailed = true } };

        foreach (var (stat, value) in stats)
        {
            var group = PlayerStatKeys.Resolve(stat)!.Group!.Value;

            if (!detail.Groups.TryGetValue(group, out var values))
            {
                detail.Groups[group] = values = [];
            }

            values[PlayerStatKeys.Names[group].First(n => n.Equals(stat, StringComparison.OrdinalIgnoreCase))] = value;
        }

        return detail;
    }

    private static Player Pl(int id, int minutes = 1500, double? rating = null, PitchPosition position = PitchPosition.DC, params (string Stat, double Value)[] stats)
    {
        return new Player { Id = id, Name = $"Player {id}", Age = 20 + id, PositionCodes = [position], StatGroups = Detail(minutes, stats), AverageRating = rating };
    }

    private static PlayerAttribute Attr(string name, int min, int max)
    {
        return new PlayerAttribute { Name = name, Category = AttributeCategory.Technical, Min = min, Max = max };
    }

    // Five players, tackles 1..5 and possession lost 5..1.
    private static List<Player> Five()
    {
        return Enumerable.Range(1, 5).Select(i => Pl(i, 1500, 5 + i * 0.5, PitchPosition.DC, (Tackles, i), (Lost, 6 - i), (Interceptions, i), (Blocks, 1))).ToList();
    }

    private void Squad(List<Player> players)
    {
        _squad.GetSquadAsync(
                Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<IReadOnlyCollection<string>?>(), Arg.Any<IReadOnlyCollection<int>?>(),
                Arg.Any<IReadOnlyCollection<string>?>(), Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(new Squad { TeamName = "Meu Clube", Players = players }));
    }

    private static FunctionScoresQuery Q(
        Dictionary<string, double> profile, string? pool = "squad", string? normalization = null, Dictionary<string, double>? caps = null,
        Dictionary<string, double>? floors = null, List<string>? invert = null, List<int>? players = null, int? minMinutes = null,
        string? format = null, List<string>? columns = null, string? positionGroup = null, string? competition = null, int? limit = null,
        Dictionary<string, Dictionary<string, double>>? derived = null, bool columnPercentiles = false, Dictionary<string, string>? ratios = null)
    {
        return new FunctionScoresQuery(
            profile, players, pool, competition, positionGroup, minMinutes, normalization, caps, floors, invert, limit, Format: format, Columns: columns,
            Derived: derived?.ToDictionary(d => d.Key, d => (IReadOnlyDictionary<string, double>)d.Value), ColumnPercentiles: columnPercentiles,
            Ratios: ratios);
    }

    private async Task<FunctionScoreReport> Ok(FunctionScoresQuery query)
    {
        var result = await _service.GetScoresAsync(query);
        Assert.True(result.IsSuccess, string.Join("; ", result.Errors.Select(e => e.Message)));
        return result.Value;
    }

    private static FunctionScorePlayer By(FunctionScoreReport report, int id)
    {
        return report.Players.Single(p => p.PlayerId == id);
    }

    // ---- the four normalisations

    [Fact]
    public async Task Percentile_scores_the_share_of_the_pool_he_beats_with_ties_counting_half()
    {
        Squad(Five());

        var report = await Ok(Q(new() { [Tackles] = 1 }));

        Assert.Equal(["Player 5", "Player 4", "Player 3", "Player 2", "Player 1"], report.Players.Select(p => p.Name));
        Assert.Equal(90, By(report, 5).Score);
        Assert.Equal(50, By(report, 3).Score);
        Assert.Equal(10, By(report, 1).Score);
        Assert.Equal([1, 2, 3, 4, 5], report.Players.Select(p => p.Rank));
        Assert.Equal(5, report.PoolSize);
        Assert.Equal("squad", report.Pool);
        Assert.Equal("percentile", report.Normalization);
        Assert.Equal(0.9, By(report, 5).Components.Single().Normalized);
    }

    [Fact]
    public async Task Weights_average_the_components_by_their_share()
    {
        Squad(Five());

        // Player 5: tackles 0.9 x 3, interceptions 0.9 x 1 -> 90; Player 1 the same flipped.
        var report = await Ok(Q(new() { [Tackles] = 3, [Interceptions] = 1 }));
        Assert.Equal(90, By(report, 5).Score);

        // Blocks are equal for everyone: 0.5 each, warned about; player 5 = (0.9 x 3 + 0.5 x 1) / 4.
        var withBlocks = await Ok(Q(new() { [Tackles] = 3, [Blocks] = 1 }));
        Assert.Equal(80, By(withBlocks, 5).Score);
        Assert.Contains(withBlocks.Warnings, w => w.StartsWith(Blocks, StringComparison.Ordinal) && w.Contains("same value"));
    }

    [Fact]
    public async Task Minmax_scores_the_place_between_the_lowest_and_the_highest()
    {
        Squad(Five());

        var report = await Ok(Q(new() { [Tackles] = 1 }, normalization: "minmax"));

        Assert.Equal(100, By(report, 5).Score);
        Assert.Equal(75, By(report, 4).Score);
        Assert.Equal(0, By(report, 1).Score);
        Assert.Equal("minmax", report.Normalization);
    }

    [Fact]
    public async Task Zscore_scores_the_normal_cumulative_of_his_deviation_from_the_pool()
    {
        Squad(Five());

        var report = await Ok(Q(new() { [Tackles] = 1 }, normalization: "zscore"));

        // 1..5: mean 3, deviation sqrt(2); player 5 sits 1.4142 above, which is 0.9214.
        var top = By(report, 5).Components.Single();
        Assert.Equal(1.4142, top.Z);
        Assert.Equal(92.14, By(report, 5).Score!.Value, 1);
        Assert.Equal(50, By(report, 3).Score);
        Assert.Equal(7.86, By(report, 1).Score!.Value, 1);
    }

    [Fact]
    public async Task Cap_scores_the_value_over_the_ceiling_and_stops_at_one()
    {
        Squad(Five());

        var report = await Ok(Q(new() { [Tackles] = 1 }, normalization: "cap", caps: new() { [Tackles] = 4 }));

        Assert.Equal(100, By(report, 5).Score);
        Assert.Equal(100, By(report, 4).Score);
        Assert.Equal(75, By(report, 3).Score);
        Assert.Equal(25, By(report, 1).Score);
        Assert.Equal(4, report.Profile.Single().Cap);
    }

    [Fact]
    public async Task Cap_with_a_floor_runs_from_the_floor_to_the_ceiling()
    {
        Squad(Five());

        // Between 2 and 4: 1 and 2 score 0, 3 scores 0.5, 4 and 5 score 1.
        var report = await Ok(Q(new() { [Tackles] = 1 }, normalization: "cap", caps: new() { [Tackles] = 4 }, floors: new() { [Tackles] = 2 }));

        Assert.Equal([0, 0, 50, 100, 100], Enumerable.Range(1, 5).Select(id => By(report, id).Score));
        Assert.Equal(2, report.Profile.Single().Floor);
    }

    [Fact]
    public async Task Rating_in_cap_mode_runs_from_five_to_eight_without_a_ceiling_given()
    {
        var players = new List<Player> { Pl(1, rating: 5.0), Pl(2, rating: 6.5), Pl(3, rating: 8.0), Pl(4, rating: 9.0) };
        Squad(players);

        var report = await Ok(Q(new() { ["rating"] = 1 }, normalization: "cap"));

        Assert.Equal([0, 50, 100, 100], Enumerable.Range(1, 4).Select(id => By(report, id).Score));
        Assert.Equal(8, report.Profile.Single().Cap);
        Assert.Equal(5, report.Profile.Single().Floor);
    }

    // ---- less is better, invert

    [Theory]
    [InlineData("percentile")]
    [InlineData("minmax")]
    [InlineData("zscore")]
    public async Task Stats_where_less_is_better_are_flipped_in_every_normalisation(string normalization)
    {
        Squad(Five());

        // Possession lost 5..1 for players 1..5: the one who loses it least (player 5) scores best.
        var report = await Ok(Q(new() { [Lost] = 1 }, normalization: normalization));

        Assert.Equal(5, report.Players[0].PlayerId);
        Assert.True(report.Profile.Single().LowerIsBetter);
    }

    [Fact]
    public async Task Cap_flips_a_stat_where_less_is_better_and_invert_flips_one_that_is_not_flipped_by_default()
    {
        Squad(Five());

        var flipped = await Ok(Q(new() { [Lost] = 1 }, normalization: "cap", caps: new() { [Lost] = 5 }));
        // Player 5 lost it once: 1 - 1/5 = 0.8; player 1 five times: 0.
        Assert.Equal(80, By(flipped, 5).Score);
        Assert.Equal(0, By(flipped, 1).Score);

        var explicitInvert = await Ok(Q(new() { [Tackles] = 1 }, normalization: "cap", caps: new() { [Tackles] = 5 }, invert: [Tackles]));
        Assert.Equal(0, By(explicitInvert, 5).Score);
        Assert.Equal(80, By(explicitInvert, 1).Score);

        // Naming one that is flipped already doesn't flip it back.
        var twice = await Ok(Q(new() { [Lost] = 1 }, invert: [Lost]));
        Assert.Equal(5, twice.Players[0].PlayerId);
    }

    // ---- sums

    [Fact]
    public async Task A_sum_of_metrics_is_one_component_with_one_ceiling()
    {
        Squad(Five());

        // Interceptions (1..5) + blocks (1): 2..6, cap 4.
        var report = await Ok(Q(new() { [$"{Interceptions}+{Blocks}"] = 1 }, normalization: "cap", caps: new() { [$"{Interceptions}+{Blocks}"] = 4 }));

        Assert.Equal($"{Interceptions}+{Blocks}", report.Profile.Single().Key);
        Assert.Equal(6, By(report, 5).Components.Single().Raw);
        Assert.Equal(100, By(report, 5).Score);
        Assert.Equal(50, By(report, 1).Score);
    }

    [Fact]
    public async Task A_player_missing_one_part_of_a_sum_has_no_value_for_it()
    {
        var withoutBlocks = Pl(6, 1500, 6, PitchPosition.DC, (Interceptions, 3));
        Squad([.. Five(), withoutBlocks]);

        var report = await Ok(Q(new() { [$"{Interceptions}+{Blocks}"] = 1, [Tackles] = 1 }, normalization: "cap",
            caps: new() { [$"{Interceptions}+{Blocks}"] = 4, [Tackles] = 5 }));

        // The tackles are missing too for him, so nothing at all: not scored.
        Assert.Null(By(report, 6).Score);
        Assert.NotNull(By(report, 6).Excluded);
    }

    // ---- missing

    [Fact]
    public async Task A_missing_component_is_left_out_and_the_weights_present_are_renormalised()
    {
        var noTackles = Pl(6, 1500, 6, PitchPosition.DC, (Interceptions, 5));
        Squad([.. Five(), noTackles]);

        var report = await Ok(Q(new() { [Tackles] = 3, [Interceptions] = 1 }));
        var partial = By(report, 6);

        // Interceptions only: he is the best of the six (tied with player 5 at 5): (4 + 0.5 + 0.5) / 6 = 5/6... of the weight present.
        Assert.Equal([Tackles], partial.Missing);
        Assert.Equal(0.25, partial.Coverage);
        Assert.Equal(Math.Round((4 + 1.0) / 6 * 100, 2), partial.Score);
        Assert.Null(partial.Components.Single(c => c.Key == Tackles).Normalized);
        Assert.Contains(report.Warnings, w => w.Contains("don't count as zero"));
        Assert.Equal(1.0, By(report, 5).Coverage);
    }

    [Fact]
    public async Task A_player_with_none_of_the_components_is_listed_last_without_a_score()
    {
        Squad([.. Five(), Pl(6, 1500, 6)]);

        var report = await Ok(Q(new() { [Tackles] = 1 }));

        Assert.Equal(6, report.Players.Last().PlayerId);
        Assert.Null(report.Players.Last().Score);
        Assert.Null(report.Players.Last().Rank);
        Assert.Equal(5, report.Scored);
    }

    [Fact]
    public async Task Under_the_minutes_a_player_is_excluded_and_does_not_count_in_the_pool()
    {
        Squad([.. Five(), Pl(6, 300, 6, PitchPosition.DC, (Tackles, 99))]);

        var report = await Ok(Q(new() { [Tackles] = 1 }, players: [5, 6]));

        Assert.Equal(5, report.PoolSize);
        Assert.Equal(90, By(report, 5).Score);
        Assert.Contains("300 minutes", By(report, 6).Excluded);
        Assert.Null(By(report, 6).Score);
    }

    // ---- attributes

    [Fact]
    public async Task Attributes_count_by_the_middle_of_a_range_and_say_so()
    {
        var players = new List<Player>
        {
            Pl(1, 1500), Pl(2, 1500), Pl(3, 1500)
        };
        players[0].Attributes = [Attr("Passing", 10, 10)];
        players[1].Attributes = [Attr("Passing", 12, 15)];
        players[2].Attributes = [new PlayerAttribute { Name = "Passing", Category = AttributeCategory.Technical }];
        Squad(players);

        var report = await Ok(Q(new() { ["attr.Passing"] = 1 }, normalization: "cap"));

        Assert.Equal(50, By(report, 1).Score);
        Assert.Null(By(report, 1).Estimated);
        Assert.Equal(13.5, By(report, 2).Components.Single().Raw);
        Assert.True(By(report, 2).Estimated);
        Assert.True(By(report, 2).Components.Single().Estimated);
        Assert.Equal(67.5, By(report, 2).Score);
        Assert.Null(By(report, 3).Score);
        Assert.Contains(report.Warnings, w => w.Contains("estimated"));
        Assert.Equal(0, report.MinMinutes);
        Assert.Equal(20, report.Profile.Single().Cap);
    }

    [Fact]
    public async Task The_read_asks_for_the_groups_and_attributes_the_profile_needs()
    {
        Squad(Five());

        await Ok(Q(new() { [Tackles] = 1, ["attr.Passing"] = 1 }));

        await _squad.Received().GetSquadAsync(
            true, false, true, Arg.Is<IReadOnlyCollection<string>?>(g => g!.SequenceEqual(new[] { "defending" })), null, null, false, false, false, false,
            Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    // ---- composites and the catalogue

    [Fact]
    public async Task A_composite_of_the_catalogue_works_as_a_profile_key()
    {
        Squad(Five());

        var report = await Ok(Q(new() { ["defensiveActionsPer90"] = 1 }, normalization: "minmax"));

        // Tackles + interceptions + blocks + clearances: the clearances aren't tracked, so nobody has it.
        Assert.All(report.Players, p => Assert.Null(p.Score));
        Assert.Contains(PercentileMetrics.DefensiveActionsPer90, report.Profile.Select(e => e.Key));
    }

    // ---- pools

    [Fact]
    public async Task The_league_pool_normalises_against_the_competitions_clubs_and_names_the_players_it_lacks()
    {
        _clubs[1] = Five().Take(3).ToList();
        _clubs[2] = Five().Skip(3).Select(p => { p.Id += 10; return p; }).ToList();

        var report = await Ok(Q(new() { [Tackles] = 1 }, pool: "league", competition: "Liga", players: [15, 999]));

        Assert.Equal("Liga", report.Competition);
        Assert.Equal(5, report.PoolSize);
        Assert.Equal([999], report.NotFound);
        Assert.Equal(5, report.PoolRead);
        Assert.Contains(report.Warnings, w => w.Contains("Not in the pool"));
        Assert.Single(report.Players);
    }

    [Fact]
    public async Task The_league_pool_without_players_scores_all_and_lists_the_best_limit()
    {
        _clubs[1] = Five();

        var report = await Ok(Q(new() { [Tackles] = 1 }, pool: "league", limit: 2));

        Assert.Equal([5, 4], report.Players.Select(p => p.PlayerId));
        Assert.Equal(5, report.Scored);
        Assert.Contains(report.Warnings, w => w.Contains("2 of 5 scored players are listed"));
        Assert.Equal(90, report.Players[0].Score);
    }

    [Fact]
    public async Task The_league_pool_reads_the_rating_and_warns_that_other_clubs_have_no_attributes()
    {
        _clubs[1] = Five();

        var report = await Ok(Q(new() { ["rating"] = 1, ["attr.Passing"] = 1 }, pool: "league"));

        Assert.Equal(5, report.Players[0].PlayerId);
        Assert.Equal(["attr.Passing"], report.Players[0].Missing);
        Assert.Equal(0.5, report.Players[0].Coverage);
        Assert.Contains(report.Warnings, w => w.Contains("attributes only for the user's squad"));
    }

    [Fact]
    public async Task The_position_group_keeps_the_pool_and_the_players_to_those_who_can_play_it()
    {
        var players = Five();
        players.Add(Pl(6, 1500, 6, PitchPosition.ST, (Tackles, 50)));
        Squad(players);

        var report = await Ok(Q(new() { [Tackles] = 1 }, positionGroup: "CB", players: [5, 6]));

        Assert.Equal(5, report.PoolSize);
        Assert.Equal(90, By(report, 5).Score);
        Assert.Contains("can't play CB", By(report, 6).Excluded);
    }

    [Fact]
    public async Task The_players_pool_is_only_the_players_given_read_from_their_own_leagues()
    {
        _clubs[1] = Five();
        _leagues.GetLeagueOfPlayerAsync(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(new CompetitionTeams("Liga", [new KnownTeam(1, "Alfa", "Liga"), new KnownTeam(2, "Beta", "Liga")]));

        // Of the five in the league, only 1, 3 and 5 are the pool: tackles 1, 3, 5.
        var report = await Ok(Q(new() { [Tackles] = 1 }, pool: "players", players: [1, 3, 5]));

        Assert.Equal(3, report.PoolSize);
        Assert.Equal(3, report.PoolRead);
        Assert.Equal([5, 3, 1], report.Players.Select(p => p.PlayerId));
        Assert.Equal(Math.Round(2.5 / 3 * 100, 2), By(report, 5).Score);
        Assert.Contains(report.Warnings, w => w.Contains("pool are rough") || w.Contains("rough"));
    }

    // #163 live checks: one player of a percentile-mode pool has nothing to be normalised against; his null score said "rough".
    [Fact]
    public async Task A_one_player_pool_says_why_his_score_is_null()
    {
        _clubs[1] = Five();
        _leagues.GetLeagueOfPlayerAsync(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(new CompetitionTeams("Liga", [new KnownTeam(1, "Alfa", "Liga"), new KnownTeam(2, "Beta", "Liga")]));

        var report = await Ok(Q(new() { [Tackles] = 1 }, pool: "players", players: [3]));

        Assert.Null(report.Players.Single().Score);
        Assert.Contains(report.Warnings, w => w.Contains("no score", StringComparison.Ordinal) && w.Contains("cap", StringComparison.Ordinal));
        Assert.DoesNotContain(report.Warnings, w => w.Contains("rough", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_one_player_pool_in_cap_mode_with_a_capped_component_still_gets_a_score()
    {
        _clubs[1] = Five();
        _leagues.GetLeagueOfPlayerAsync(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(new CompetitionTeams("Liga", [new KnownTeam(1, "Alfa", "Liga"), new KnownTeam(2, "Beta", "Liga")]));

        var report = await Ok(Q(new() { [Tackles] = 1, [Interceptions] = 1 }, pool: "players", players: [3], normalization: "cap", caps: new() { [Tackles] = 6 }));

        Assert.NotNull(report.Players.Single().Score);
        Assert.DoesNotContain(report.Warnings, w => w.Contains("he gets no score", StringComparison.Ordinal));
    }

    // #163 live checks: "3 of 34 listed" while 25 were scored: the 9 with no score are not counted as listed players.
    [Fact]
    public async Task The_limit_warning_counts_scored_players_as_the_total_does()
    {
        var players = Five();
        players.Add(Pl(6, 0));
        _clubs[1] = players;

        var report = await Ok(Q(new() { [Tackles] = 1 }, pool: "league", limit: 2, minMinutes: 0));

        Assert.Equal(5, report.Scored);
        Assert.Contains(report.Warnings, w => w.Contains("2 of 5 scored players are listed", StringComparison.Ordinal));
    }

    // #171: the cause of a player the game couldn't place is in the warnings; the "not in the pool" line points at it.
    [Fact]
    public async Task A_player_the_game_failed_to_place_is_not_blamed_on_the_league_being_unfound()
    {
        _clubs[1] = Five();
        _leagues.GetLeagueOfPlayerAsync(1, Arg.Any<CancellationToken>())
            .Returns(new CompetitionTeams("Liga", [new KnownTeam(1, "Alfa", "Liga")]));
        _leagues.GetLeagueOfPlayerAsync(77, Arg.Any<CancellationToken>())
            .Returns<Task<CompetitionTeams?>>(_ => throw new FootballManager.Application.Exceptions.PlayerNotLocatedException("the game couldn't read his club's division in the player search"));

        var report = await Ok(Q(new() { [Tackles] = 1 }, pool: "players", players: [1, 77]));

        Assert.Equal([77], report.NotFound);
        Assert.Contains(report.Warnings, w => w.Contains("Player 77 isn't ranked: the game couldn't read his club's division", StringComparison.Ordinal));
        Assert.Contains(report.Warnings, w => w.StartsWith("Not in the pool: 77.", StringComparison.Ordinal) && w.Contains("warning(s) above", StringComparison.Ordinal));
        Assert.DoesNotContain(report.Warnings, w => w.Contains("couldn't be found or read", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_players_pool_needs_ids()
    {
        var result = await _service.GetScoresAsync(Q(new() { [Tackles] = 1 }, pool: "players"));

        Assert.True(result.HasError<ValidationError>());
    }

    [Theory]
    [InlineData("shortlist", ScoutingSource.Shortlist)]
    [InlineData("recommendations", ScoutingSource.Recommendations)]
    [InlineData("search", ScoutingSource.Search)]
    public async Task The_scouting_pools_read_the_list_with_the_groups_and_scout_it_for_players(string pool, ScoutingSource source)
    {
        var list = new ScoutedPlayerList
        {
            Source = source,
            Total = 7,
            Scanned = source == ScoutingSource.Search ? 500 : null,
            Players = Enumerable.Range(1, 5).Select(i => new ScoutedPlayer
            {
                Id = 100 + i,
                Name = $"Scout {i}",
                Age = 20,
                Club = "Gama",
                StatGroups = Detail(1000, (Tackles, i)),
                BestPosition = new TacticalPosition(PitchPosition.DC)
            }).ToList()
        };
        _scouting.GetPlayersAsync(
                Arg.Any<ScoutingSource>(), Arg.Any<int?>(), Arg.Any<FocusPool>(), Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<int?>(),
                Arg.Any<IReadOnlyCollection<string>?>(), Arg.Any<int?>(), Arg.Any<string?>(), Arg.Any<int?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(list));

        var report = await Ok(new FunctionScoresQuery(new Dictionary<string, double> { [Tackles] = 1 }, null, pool, ScanLimit: source == ScoutingSource.Search ? 300 : null));

        Assert.Equal(pool, report.Pool);
        Assert.Equal(90, report.Players[0].Score);
        Assert.Equal("Gama", report.Players[0].Club);
        Assert.Contains(report.Warnings, w => w.Contains("5 of the 7 players"));

        var search = source == ScoutingSource.Search;
        await _scouting.Received().GetPlayersAsync(
            source, null, Arg.Any<FocusPool>(), false, false, false, search ? 200 : null,
            Arg.Is<IReadOnlyCollection<string>?>(g => g!.SequenceEqual(new[] { "defending" })), search ? 900 : null, null, search ? 300 : null, false,
            Arg.Any<CancellationToken>());
    }

    // #192: free agents and unplayed youths come with no minutes and no club; they were scored as if read, without a word.
    [Fact]
    public async Task The_search_pool_warns_how_many_players_read_have_no_stats_this_season()
    {
        var list = new ScoutedPlayerList
        {
            Source = ScoutingSource.Search,
            Total = 6,
            Scanned = 6,
            Players = Enumerable.Range(1, 6).Select(i => new ScoutedPlayer
            {
                Id = 100 + i,
                Name = $"Free {i}",
                Age = 20,
                Club = i <= 4 ? null : "Gama",
                StatGroups = i <= 4 ? Detail(0) : Detail(1000, (Tackles, i)),
                BestPosition = new TacticalPosition(PitchPosition.DC)
            }).ToList()
        };
        _scouting.GetPlayersAsync(
                Arg.Any<ScoutingSource>(), Arg.Any<int?>(), Arg.Any<FocusPool>(), Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<int?>(),
                Arg.Any<IReadOnlyCollection<string>?>(), Arg.Any<int?>(), Arg.Any<string?>(), Arg.Any<int?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(list));

        var report = await Ok(new FunctionScoresQuery(new Dictionary<string, double> { [Tackles] = 1 }, null, "search", MinMinutes: 0));

        var warning = Assert.Single(report.Warnings, w => w.Contains("no minutes this season", StringComparison.Ordinal));
        Assert.StartsWith("4 of the 6 players read", warning, StringComparison.Ordinal);
    }

    // #192 (review): the game reads an unplayed player's stats as 0; scored, that 0 sat in the distribution and inflated those who played.
    [Fact]
    public async Task Players_without_minutes_are_left_out_of_the_stat_components_and_do_not_bend_the_distribution()
    {
        ScoutingList(Enumerable.Range(1, 10).Select(i => new ScoutedPlayer
        {
            Id = 100 + i,
            Name = $"Player {i}",
            Age = 20,
            Club = i <= 4 ? null : "Gama",
            StatGroups = i <= 4 ? Detail(0, (Tackles, 0)) : Detail(1000, (Tackles, i - 4)),
            BestPosition = new TacticalPosition(PitchPosition.DC)
        }).ToList());

        var report = await Ok(new FunctionScoresQuery(new Dictionary<string, double> { [Tackles] = 1 }, null, "search", MinMinutes: 0));

        // Played: 1..6 tackles, scored among themselves alone (percentile of 6 values: 1 -> 8.33, 6 -> 91.67), not among ten with four zeros.
        Assert.Equal(10, report.PoolSize);
        Assert.Equal(8.33, By(report, 105).Score);
        Assert.Equal(91.67, By(report, 110).Score);
        Assert.All(report.Players.Where(p => p.PlayerId <= 104), p =>
        {
            Assert.Null(p.Score);
            Assert.Equal(0, p.Coverage);
            Assert.Equal([Tackles], p.Missing);
            Assert.NotNull(p.Excluded);
        });
        Assert.Equal(1, By(report, 110).Coverage);
        Assert.Contains(report.Warnings, w => w.StartsWith("4 of the 10 players read", StringComparison.Ordinal) && w.Contains("left out of the stat-based components", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_minutes_cut_off_takes_players_without_minutes_out_of_the_pool_size_too()
    {
        ScoutingList(Enumerable.Range(1, 5).Select(i => new ScoutedPlayer
        {
            Id = 100 + i,
            Name = $"Player {i}",
            Age = 20,
            Club = "Gama",
            StatGroups = i <= 2 ? Detail(0, (Tackles, 0)) : Detail(1000, (Tackles, i)),
            BestPosition = new TacticalPosition(PitchPosition.DC)
        }).ToList());

        var report = await Ok(new FunctionScoresQuery(new Dictionary<string, double> { [Tackles] = 1 }, null, "search", MinMinutes: 900));

        Assert.Equal(3, report.PoolSize);
        Assert.Equal(16.67, By(report, 103).Score);
        Assert.Equal(83.33, By(report, 105).Score);
    }

    [Fact]
    public async Task In_the_squad_a_player_without_minutes_is_not_scored_on_stats_but_still_on_attributes()
    {
        var players = Five();
        players[0] = Pl(1, 0, null, PitchPosition.DC, (Tackles, 0));
        players[0].Attributes = [Attr("Passing", 10, 10)];
        foreach (var p in players.Skip(1))
        {
            p.Attributes = [Attr("Passing", 12, 12)];
        }

        Squad(players);

        var stats = await Ok(Q(new() { [Tackles] = 1 }, minMinutes: 0));
        Assert.Null(By(stats, 1).Score);
        Assert.Equal(0, By(stats, 1).Coverage);
        Assert.Equal(87.5, By(stats, 5).Score);
        Assert.Equal(5, stats.PoolSize);

        var attributes = await Ok(Q(new() { ["attr.Passing"] = 1 }, minMinutes: 0));
        Assert.NotNull(By(attributes, 1).Score);
        Assert.Equal(1, By(attributes, 1).Coverage);
    }

    // Codex (#194): a price comes from his contract, so a player without minutes keeps it on a price-only profile.
    [Fact]
    public async Task A_player_without_minutes_keeps_his_price_component()
    {
        var players = Priced();
        players[0] = Pl(1, 0, null, PitchPosition.DC, (Tackles, 0));
        players[0].Contract = new PlayerContract { Value = "10K R$ - 20K R$", Wage = new MoneyValue { Amount = 1000, Display = "x" } };
        Squad(players);

        var report = await Ok(Q(new() { ["wageAmount"] = 1 }, minMinutes: 0));

        Assert.NotNull(By(report, 1).Score);
        Assert.Equal(1, By(report, 1).Coverage);
    }

    private void ScoutingList(List<ScoutedPlayer> players)
    {
        var list = new ScoutedPlayerList { Source = ScoutingSource.Search, Total = players.Count, Scanned = players.Count, Players = players };
        _scouting.GetPlayersAsync(
                Arg.Any<ScoutingSource>(), Arg.Any<int?>(), Arg.Any<FocusPool>(), Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<int?>(),
                Arg.Any<IReadOnlyCollection<string>?>(), Arg.Any<int?>(), Arg.Any<string?>(), Arg.Any<int?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(list));
    }

    [Fact]
    public async Task The_game_not_answering_is_an_error()
    {
        _squad.GetSquadAsync(
                Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<IReadOnlyCollection<string>?>(), Arg.Any<IReadOnlyCollection<int>?>(),
                Arg.Any<IReadOnlyCollection<string>?>(), Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(Result.Fail<Squad>(new GameUnavailableError("busy")));

        var result = await _service.GetScoresAsync(Q(new() { [Tackles] = 1 }));

        Assert.True(result.HasError<GameUnavailableError>());
    }

    // ---- formats

    [Fact]
    public async Task Table_gives_a_header_and_rows_of_the_columns_asked_for()
    {
        var players = Five();
        players[4].Attributes = [Attr("Passing", 12, 15)];
        Squad(players);

        var report = await Ok(Q(new() { [Tackles] = 1 }, format: "table", columns: ["rank", "name", "score", Tackles, "attr.Passing", "age"], limit: 2));

        Assert.Empty(report.Players);
        Assert.Equal(["rank", "name", "score", Tackles, "attr.Passing", "age"], report.Table!.Columns);
        Assert.Equal(2, report.Table.Rows.Count);
        Assert.Equal([1, "Player 5", 90.0, 5.0, 13.5, 25], report.Table.Rows[0]);
        Assert.Equal(2, report.Table.Rows[1][0]);
        Assert.Contains(report.Warnings, w => w.Contains("middle of the range"));
    }

    [Fact]
    public async Task Table_without_columns_has_the_default_ones_and_the_profile_raw()
    {
        Squad(Five());

        var report = await Ok(Q(new() { [Tackles] = 1, ["rating"] = 1 }, format: "table"));

        Assert.Equal(["rank", "name", "age", "club", "minutes", "score", Tackles, "rating"], report.Table!.Columns);
        Assert.Equal(5, report.Table.Rows.Count);
    }

    [Fact]
    public async Task Csv_text_uses_semicolons_dots_and_quotes_what_needs_them()
    {
        var table = new PlayerTable
        {
            Columns = ["name", "score", "ok", "note"],
            Rows = [["A; B", 12.5, true, null], ["Say \"hi\"", 3.0, false, "x\ny"]]
        };

        var csv = PlayerTableCsv.Write(table);

        Assert.Equal("name;score;ok;note\n\"A; B\";12.5;true;\n\"Say \"\"hi\"\"\";3;false;\"x\ny\"\n", csv);
    }

    [Fact]
    public async Task Csv_is_written_with_the_invariant_culture()
    {
        var previous = Thread.CurrentThread.CurrentCulture;

        try
        {
            Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("pt-BR");
            var csv = PlayerTableCsv.Write(new PlayerTable { Columns = ["x"], Rows = [[1234.5678]] });

            Assert.Equal("x\n1234.5678\n", csv);
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = previous;
        }

        await Task.CompletedTask;
    }

    [Fact]
    public async Task Formats_and_columns_are_validated()
    {
        Squad(Five());

        Assert.True((await _service.GetScoresAsync(Q(new() { [Tackles] = 1 }, format: "xml"))).HasError<ValidationError>());
        Assert.True((await _service.GetScoresAsync(Q(new() { [Tackles] = 1 }, format: "table", columns: ["nope"]))).HasError<ValidationError>());
        Assert.True((await _service.GetScoresAsync(Q(new() { [Tackles] = 1 }, columns: ["name"]))).HasError<ValidationError>());
        Assert.True((await _service.GetScoresAsync(Q(new() { [Tackles] = 1 }, format: "csv", columns: ["attr.Hidden"]))).HasError<ValidationError>());
    }

    // ---- the profile's validation

    [Fact]
    public async Task A_bad_profile_is_refused_with_what_was_wrong()
    {
        var empty = await _service.GetScoresAsync(Q(new()));
        var unknown = await _service.GetScoresAsync(Q(new() { ["nope"] = 1 }));
        var total = await _service.GetScoresAsync(Q(new() { ["saves"] = 1 }));
        var hidden = await _service.GetScoresAsync(Q(new() { ["attr.Ambition"] = 1 }));
        var zero = await _service.GetScoresAsync(Q(new() { [Tackles] = 0 }));
        var negative = await _service.GetScoresAsync(Q(new() { [Tackles] = -1 }));
        var duplicate = await _service.GetScoresAsync(Q(new() { [Tackles] = 1, ["defending." + Tackles] = 1 }));
        var sumTwice = await _service.GetScoresAsync(Q(new() { [$"{Tackles}+{Tackles}"] = 1 }));

        foreach (var result in new[] { empty, unknown, total, hidden, zero, negative, duplicate, sumTwice })
        {
            Assert.True(result.HasError<ValidationError>());
        }

        Assert.Contains("hidden attribute", string.Join(' ', hidden.Errors.OfType<ValidationError>().SelectMany(e => e.ErrorMessages)));
        Assert.Contains("season total", string.Join(' ', total.Errors.OfType<ValidationError>().SelectMany(e => e.ErrorMessages)));
    }

    [Fact]
    public async Task Caps_floors_and_the_other_options_are_checked()
    {
        Squad(Five());
        var profile = new Dictionary<string, double> { [Tackles] = 1 };

        var results = new[]
        {
            Q(profile, caps: new() { [Tackles] = 4 }),
            Q(profile, floors: new() { [Tackles] = 1 }),
            Q(profile, normalization: "cap", caps: new() { [Tackles] = 0 }),
            Q(profile, normalization: "cap", caps: new() { ["rating"] = 4 }),
            Q(profile, normalization: "cap", caps: new() { [Tackles] = 2 }, floors: new() { [Tackles] = 2 }),
            Q(profile, normalization: "cap", floors: new() { [Tackles] = 2 }),
            Q(profile, invert: ["rating"]),
            Q(profile, normalization: "magic"),
            Q(profile, pool: "moon"),
            Q(profile, pool: "squad", competition: "Liga"),
            Q(profile, positionGroup: "XX"),
            Q(profile, minMinutes: 99999),
            Q(profile, limit: 0)
        };

        foreach (var query in results)
        {
            Assert.True((await _service.GetScoresAsync(query)).HasError<ValidationError>(), JsonSerializer.Serialize(query));
        }
    }

    [Fact]
    public async Task A_metric_without_a_ceiling_in_cap_mode_falls_back_to_the_percentile_and_says_so()
    {
        Squad(Five());

        var report = await Ok(Q(new() { [Tackles] = 1, [Interceptions] = 1 }, normalization: "cap", caps: new() { [Tackles] = 5 }));

        // Tackles: 5/5 = 1; interceptions: percentile 0.9 -> (1 + 0.9) / 2.
        Assert.Equal(95, By(report, 5).Score);
        Assert.Contains(report.Warnings, w => w.Contains("normalised by percentile"));
    }

    // ---- review fixes: sums, minimal groups, the players pool's limits, team context, ratings

    [Fact]
    public async Task A_sum_flips_only_when_every_part_is_less_is_better_and_a_mix_is_refused()
    {
        var players = Enumerable.Range(1, 5).Select(i => Pl(i, 1500, 6, PitchPosition.DC, (Lost, i), ("foulsPer90", i), (Tackles, i))).ToList();
        Squad(players);

        var both = await Ok(Q(new() { [$"{Lost}+foulsPer90"] = 1 }));
        Assert.True(both.Profile.Single().LowerIsBetter);
        Assert.Equal(1, both.Players[0].PlayerId);

        var mixed = await _service.GetScoresAsync(Q(new() { [$"{Tackles}+{Lost}"] = 1 }));
        Assert.True(mixed.HasError<ValidationError>());
        Assert.Contains("mixes", string.Join(' ', mixed.Errors.OfType<ValidationError>().SelectMany(e => e.ErrorMessages)));

        var rate = await _service.GetScoresAsync(Q(new() { ["badPassRate+shotRate"] = 1 }));
        Assert.True(rate.HasError<ValidationError>());
        var onlyBad = await _service.GetScoresAsync(Q(new() { ["badPassRate"] = 1 }));
        Assert.True(onlyBad.IsSuccess);
        Assert.True(onlyBad.Value.Profile.Single().LowerIsBetter);
    }

    [Fact]
    public async Task A_profile_of_ratings_and_attributes_still_reads_a_stat_group_for_the_squads_minutes()
    {
        Squad(Five());

        var report = await Ok(Q(new() { ["rating"] = 1 }));

        Assert.Equal(5, report.PoolSize);
        await _squad.Received().GetSquadAsync(
            false, false, true, Arg.Is<IReadOnlyCollection<string>?>(g => g!.SequenceEqual(new[] { "shooting" })), null, null, false, false, false, false,
            Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task The_players_pool_takes_at_most_twenty_ids()
    {
        var result = await _service.GetScoresAsync(Q(new() { [Tackles] = 1 }, pool: "players", players: Enumerable.Range(1, 21).ToList()));

        Assert.True(result.HasError<ValidationError>());
        await _leagues.DidNotReceive().GetLeagueOfPlayerAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task The_players_pool_stops_searching_once_three_leagues_are_read()
    {
        var calls = 0;
        _leagues.GetLeagueOfPlayerAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            calls++;
            var n = call.Arg<int>();
            _clubs[n + 100] = [Pl(n, 1500, 6, PitchPosition.DC, (Tackles, n))];
            return new CompetitionTeams($"Liga {n}", [new KnownTeam(n + 100, $"Clube {n}", $"Liga {n}")]);
        });

        var report = await Ok(Q(new() { [Tackles] = 1 }, pool: "players", players: [1, 2, 3, 4, 5, 6]));

        Assert.Equal(3, calls);
        Assert.Equal([4, 5, 6], report.NotFound);
        Assert.Contains(report.Warnings, w => w.Contains("league limit"));
    }

    [Fact]
    public async Task Team_context_composites_work_in_the_league_players_and_squad_pools_and_are_refused_for_lists()
    {
        var shots = (PlayerStatKeys.Passing.PassesAttemptedPer90, 40.0);
        Player Attacker(int id, double passes) => Pl(id, 1800, 6, PitchPosition.AMC, (PlayerStatKeys.Passing.PassesAttemptedPer90, passes),
            (PlayerStatKeys.Creating.CrossAttemptsPer90, 2), (PlayerStatKeys.Shooting.ShotsPer90, 2));
        _ = shots;
        _clubs[1] = [Attacker(1, 20), Attacker(2, 40), Attacker(3, 60)];
        _clubs[2] = [Attacker(4, 30), Attacker(5, 30)];
        _leagues.GetLeagueOfPlayerAsync(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(new CompetitionTeams("Liga", [new KnownTeam(1, "Alfa", "Liga"), new KnownTeam(2, "Beta", "Liga")]));

        var profile = new Dictionary<string, double> { ["attackingActionShare"] = 1 };
        var viaPlayers = await Ok(Q(profile, pool: "players", players: [1, 2, 3, 4], minMinutes: 900));
        var viaLeague = await Ok(Q(profile, pool: "league", players: [1, 2, 3, 4], minMinutes: 900));

        // The share is of his own club's attacking actions: the most-passing player of the first club has the biggest share.
        Assert.Equal(3, viaPlayers.Players[0].PlayerId);
        Assert.Equal(viaLeague.Players.Select(p => p.PlayerId), viaPlayers.Players.Select(p => p.PlayerId));
        Assert.All(viaPlayers.Players, p => Assert.NotNull(p.Components!.Single().Raw));

        Squad([Attacker(1, 20), Attacker(2, 40), Attacker(3, 60)]);
        var squad = await Ok(Q(profile, pool: "squad", minMinutes: 900));
        Assert.Equal(3, squad.Players[0].PlayerId);

        foreach (var list in new[] { "search", "shortlist", "recommendations" })
        {
            var refused = await _service.GetScoresAsync(Q(profile, pool: list));
            Assert.True(refused.HasError<ValidationError>());
            var column = await _service.GetScoresAsync(Q(new() { [Tackles] = 1 }, pool: list, format: "table", columns: ["defensiveActionShare"]));
            Assert.True(column.HasError<ValidationError>());
        }

        Assert.True(ScoutedPlayerTables.Plan("table", ["attackingActionShare"]).IsFailed);
    }

    [Fact]
    public async Task A_scouted_players_rating_is_the_usages_and_a_peers_falls_back_to_it()
    {
        var detail = Detail(1000, (Tackles, 3));
        detail.Usage.AverageRating = 7.2;
        var scouted = new ScoutedPlayer { Id = 1, Name = "S", StatGroups = detail };
        Assert.Equal(7.2, ScorePlayer.From(scouted).Rating);

        var peer = new PeerPlayer(2, "P", 1, "Alfa", [PositionGroup.CB], PositionGroup.CB, 1000, detail);
        Assert.Equal(7.2, ScorePlayer.From(peer).Rating);
        Assert.Null(ScorePlayer.From(new ScoutedPlayer { Id = 3, Name = "N" }).Rating);

        _scouting.GetPlayersAsync(
                Arg.Any<ScoutingSource>(), Arg.Any<int?>(), Arg.Any<FocusPool>(), Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<int?>(),
                Arg.Any<IReadOnlyCollection<string>?>(), Arg.Any<int?>(), Arg.Any<string?>(), Arg.Any<int?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(new ScoutedPlayerList { Total = 1, Players = [scouted] }));

        var report = await Ok(Q(new() { ["rating"] = 1 }, pool: "shortlist", normalization: "cap"));
        Assert.Equal(Math.Round((7.2 - 5) / 3 * 100, 2), report.Players.Single().Score);
    }

    [Fact]
    public async Task The_allan_effort_heuristic_warns_and_the_answer_is_lean()
    {
        Squad(Five());

        var report = await Ok(Q(new() { ["allanEffortScore"] = 1, ["attr.Passing"] = 1 }));

        Assert.Contains(PercentileMetrics.AllanEffortWarning, report.Warnings);
        Assert.All(report.Players, p => Assert.Null(p.Estimated));
        Assert.All(report.Players.Where(p => p.Score is not null), p => Assert.All(p.Components, c => Assert.Null(c.Estimated)));
        Assert.Contains(report.Players, p => p.Missing is not null);
    }

    [Fact]
    public async Task The_search_pool_reads_readLimit_players()
    {
        _scouting.GetPlayersAsync(
                Arg.Any<ScoutingSource>(), Arg.Any<int?>(), Arg.Any<FocusPool>(), Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<int?>(),
                Arg.Any<IReadOnlyCollection<string>?>(), Arg.Any<int?>(), Arg.Any<string?>(), Arg.Any<int?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(new ScoutedPlayerList { Players = [] }));

        await _service.GetScoresAsync(new FunctionScoresQuery(new Dictionary<string, double> { [Tackles] = 1 }, Pool: "search", ReadLimit: 80));
        await _scouting.Received().GetPlayersAsync(
            ScoutingSource.Search, null, Arg.Any<FocusPool>(), false, false, false, 80, Arg.Any<IReadOnlyCollection<string>?>(), Arg.Any<int?>(), null,
            null, false, Arg.Any<CancellationToken>());

        Assert.True((await _service.GetScoresAsync(new FunctionScoresQuery(new Dictionary<string, double> { [Tackles] = 1 }, Pool: "squad", ReadLimit: 10))).IsFailed);
    }

    // ---- the skill's Allan FCL views (allanFcl of the real presets.json): every view runs as one call

    private static string SkillPresetsPath([CallerFilePath] string path = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, "..", "..", "skills", "fm-moneyball-recruitment", "presets.json"));

    public static TheoryData<string> AllanViews
    {
        get
        {
            using var document = JsonDocument.Parse(File.ReadAllText(SkillPresetsPath()));
            return new TheoryData<string>(document.RootElement.GetProperty("allanFcl").GetProperty("views").EnumerateObject().Select(v => v.Name));
        }
    }

    // A column of a view is a key, a sum of keys or a derived metric of the section; a column worked out by hand is left to the client.
    private static (List<string> Columns, List<string> Extra) AllanColumns(JsonElement view)
    {
        List<string> Keys(string property) => !view.TryGetProperty(property, out var list) ? [] : list.EnumerateArray()
            .Where(c => !c.TryGetProperty("byHand", out _))
            .Select(c => c.TryGetProperty("key", out var key) ? key.GetString()! : c.TryGetProperty("derived", out var name) ? name.GetString()!
                : string.Join('+', c.GetProperty("sum").EnumerateArray().Select(s => s.GetString())))
            .ToList();

        return (Keys("columns"), Keys("extra"));
    }

    [Theory]
    [MemberData(nameof(AllanViews))]
    public async Task An_allan_view_of_the_skill_is_one_table_call_with_a_percentile_per_column(string id)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(SkillPresetsPath()));
        var section = document.RootElement.GetProperty("allanFcl");
        var view = section.GetProperty("views").GetProperty(id);

        var derived = section.GetProperty("derived").EnumerateObject().ToDictionary(
            d => d.Name, d => d.Value.GetProperty("parts").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetDouble()));
        var profile = view.GetProperty("rank").GetProperty("profile").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetDouble());
        var (columns, extra) = AllanColumns(view);

        Assert.InRange(columns.Count, 5, PlayerColumns.MaxColumns);
        Assert.InRange(extra.Count, 0, PlayerColumns.MaxColumns);

        // Every stat of the domain, so each read of the view has a number.
        var stats = PlayerStatKeys.Names.SelectMany(g => g.Value).ToList();
        var players = Enumerable.Range(1, 6).Select(i => Pl(i, 1500, 5 + i * 0.5, PitchPosition.DC,
            stats.Select(s => (s, s.EndsWith("Percentage", StringComparison.Ordinal) ? 40.0 + i * 3 : i * 0.7 + 0.1)).ToArray())).ToList();
        Squad(players);

        foreach (var set in new[] { columns, extra }.Where(s => s.Count > 0))
        {
            var report = await Ok(Q(profile, format: "table", columns: set, columnPercentiles: true, derived: derived, minMinutes: 900));

            Assert.Equal(6, report.Scored);
            Assert.Equal(set.Count, report.Table!.Columns.Count(c => !c.EndsWith(".pct", StringComparison.Ordinal)));
            Assert.All(report.Table.Columns.Where(c => c.EndsWith(".pct", StringComparison.Ordinal)), c => Assert.Contains(c[..^4], report.Table.Columns));
            Assert.All(derived.Keys.Where(set.Contains), name => Assert.Contains($"{name}.pct", report.Table.Columns));

            if (set.Contains("rating"))
            {
                Assert.Contains("rating.pct", report.Table.Columns, StringComparer.Ordinal);
            }
        }
    }

    // ---- recipes: named searches as data (issue #188)

    private static readonly string[] SearchPositions = ["GK", "DR", "DC", "DL", "WBR", "WBL", "DM", "MR", "MC", "ML", "AMR", "AMC", "AML", "ST"];

    private static readonly string[] QuickFilters =
    [
        "TransferListed", "ListedForLoan", "OutOfContract", "ContractExpiring", "HomeGrown", "Unhappy", "TwoFooted", "Goalkeepers", "Defenders",
        "Midfielders", "Attackers", "HighKnowledge", "NoWorkPermitNeeded"
    ];

    public static TheoryData<string> AllanRecipes
    {
        get
        {
            using var document = JsonDocument.Parse(File.ReadAllText(SkillPresetsPath()));
            return new TheoryData<string>(document.RootElement.GetProperty("allanFcl").GetProperty("recipes").GetProperty("list").EnumerateArray().Select(r => r.GetProperty("id").GetString()!));
        }
    }

    [Fact]
    public void The_recipes_ship_the_brazil_searches_and_a_young_variant()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(SkillPresetsPath()));
        var recipes = document.RootElement.GetProperty("allanFcl").GetProperty("recipes");

        Assert.Equal(
            ["Avançados Brasil", "Pontas Brasil", "Laterais Brasil", "Volantes Brasil", "Zagueiros Brasil", "Goleiros Brasil"],
            recipes.GetProperty("list").EnumerateArray().Select(r => r.GetProperty("name").GetString()));
        Assert.Equal(23, recipes.GetProperty("variants")[0].GetProperty("override").GetProperty("search").GetProperty("maxAge").GetInt32());
        Assert.Equal("Jovens", recipes.GetProperty("variants")[0].GetProperty("name").GetString());
        Assert.True(recipes.GetProperty("fromCurrentSearch").TryGetProperty("template", out _));

        var striker = recipes.GetProperty("list")[0];
        Assert.Equal(["ST"], striker.GetProperty("search").GetProperty("positions").EnumerateArray().Select(p => p.GetString()));
        Assert.Equal(29, striker.GetProperty("search").GetProperty("maxAge").GetInt32());
        Assert.Equal(3, striker.GetProperty("divisions").GetArrayLength());
    }

    [Theory]
    [MemberData(nameof(AllanRecipes))]
    public async Task A_recipe_is_data_the_tools_accept_and_its_cost_benefit_ratio_runs(string id)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(SkillPresetsPath()));
        var section = document.RootElement.GetProperty("allanFcl");
        var recipe = section.GetProperty("recipes").GetProperty("list").EnumerateArray().Single(r => r.GetProperty("id").GetString() == id);
        var view = section.GetProperty("views").GetProperty(recipe.GetProperty("view").GetString()!);

        // Who to look for: only values run_player_search takes.
        var viewGroups = view.GetProperty("positionGroups").EnumerateArray().Select(g => g.GetString()).ToList();
        var groups = recipe.GetProperty("positionGroups").EnumerateArray().Select(g => g.GetString()).ToList();
        Assert.NotEmpty(groups);
        Assert.All(groups, g => Assert.Contains(g, viewGroups));

        var search = recipe.GetProperty("search");
        var positions = search.GetProperty("positions").EnumerateArray().Select(p => p.GetString()!).ToList();
        Assert.NotEmpty(positions);
        Assert.All(positions, p => Assert.Contains(p, SearchPositions));
        Assert.All(groups, g => Assert.Contains(positions, p => PositionGroups.Of(Enum.Parse<PitchPosition>(p, true)).ToString() == g));
        Assert.InRange(search.GetProperty("maxAge").GetInt32(), 15, 45);
        Assert.All(search.GetProperty("quickFilters").EnumerateArray(), f => Assert.Contains(f.GetString(), QuickFilters));
        Assert.Contains(search.GetProperty("interestType").GetString(), new[] { "TransferOrLoan", "TransferOnly", "LoanOnly", "NotConsidered" });
        Assert.Contains(search.GetProperty("interestLevel").GetString(), new[] { "Interested", "SlightInterest", "Doubtful" });

        // The conditions: the shape of run_player_search's conditions argument, the editor's minute steps, the minutes step by phase from the section.
        var minutes = section.GetProperty("minMinutes");
        var steps = new[] { 0, 1000, 2000, 3000, 4000, 5000 };
        var conditions = recipe.GetProperty("conditions").EnumerateArray().ToList();
        Assert.Equal(["Divisão", "Minutos"], conditions.Select(c => c.GetProperty("condition").GetString()).Order());

        foreach (var condition in conditions)
        {
            Assert.All(condition.EnumerateObject(), p => Assert.Contains(p.Name, new[] { "condition", "min", "max", "values", "compare", "operator", "note", "phaseMin" }));

            if (condition.TryGetProperty("min", out var min))
            {
                Assert.Contains(min.GetInt32(), steps);
            }

            if (condition.TryGetProperty("phaseMin", out var phase))
            {
                Assert.All(phase.EnumerateObject(), p => Assert.Contains(p.Value.GetInt32(), steps));
                Assert.Equal(minutes.GetProperty("midSeasonMax").GetInt32(), phase.GetProperty("midSeason").GetInt32());
                Assert.Equal(minutes.GetProperty("endOfSeason").GetInt32(), phase.GetProperty("endOfSeason").GetInt32());
            }
        }


        // Two lists on purpose: divisions are league-pool competition names, the condition's values are the editor's labels.
        var editor = conditions.Single(c => c.GetProperty("condition").GetString() == "Divisão").GetProperty("values").EnumerateArray().Select(v => v.GetString()!).ToList();
        var leagueNames = recipe.GetProperty("divisions").EnumerateArray().Select(v => v.GetString()!).ToList();
        Assert.All(editor, v => Assert.Matches("^Campeonato Brasileiro Série [ABC]$", v));
        Assert.All(leagueNames, v => Assert.Matches("^Brasileirão Série [ABC]$", v));
        Assert.NotEqual(editor, leagueNames);
        Assert.Equal("sideBySide", recipe.GetProperty("costBenefit").GetProperty("defaultReading").GetString());

        // Where to rank and the value for money: the ratio is the one the call takes, over the view's performance metric.
        var cost = recipe.GetProperty("costBenefit");
        var derived = section.GetProperty("derived").EnumerateObject().ToDictionary(
            d => d.Name, d => d.Value.GetProperty("parts").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetDouble()));
        var ratios = cost.GetProperty("ratios").EnumerateObject().ToDictionary(r => r.Name, r => r.Value.GetString()!);
        var performance = cost.GetProperty("performance").GetString()!;
        Assert.All(ratios.Values, r => Assert.StartsWith(performance + "/", r, StringComparison.Ordinal));

        var players = Priced();
        Squad(players);
        var columns = new List<string> { "name" };
        columns.AddRange(ratios.Keys);
        columns.AddRange(cost.GetProperty("columns").EnumerateArray().Select(c => c.GetString()!));

        var profile = view.GetProperty("rank").GetProperty("profile").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetDouble());
        var report = await Ok(Q(profile, format: "table", columns: columns, columnPercentiles: true, derived: derived.Where(d => d.Key == performance).ToDictionary(d => d.Key, d => d.Value), ratios: ratios, minMinutes: 900));

        Assert.All(ratios.Keys, name => Assert.Contains($"{name}.pct", report.Table!.Columns));
    }

    [Fact]
    public void The_allan_section_has_no_weighted_presets_and_gives_the_sheets_thresholds_and_indices_as_data()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(SkillPresetsPath()));
        var root = document.RootElement;
        var section = root.GetProperty("allanFcl");

        Assert.All(new[] { "profiles", "grades", "layouts" }, name => Assert.False(root.TryGetProperty(name, out _), name));
        Assert.True(root.TryGetProperty("mustermann", out _));
        Assert.Equal(
            ["am", "b2b", "cb", "dm", "fb", "fw", "gk", "overall", "team"], section.GetProperty("views").EnumerateObject().Select(v => v.Name).Order());

        var minutes = section.GetProperty("minMinutes");
        Assert.Equal(900, minutes.GetProperty("midSeason").GetInt32());
        Assert.Equal(1000, minutes.GetProperty("midSeasonMax").GetInt32());
        Assert.Equal(2000, minutes.GetProperty("endOfSeason").GetInt32());

        var bands = section.GetProperty("bands");
        Assert.Equal(6.6, bands.GetProperty("rating").GetProperty("red").GetDouble());
        Assert.Equal(7.0, bands.GetProperty("rating").GetProperty("green").GetDouble());
        Assert.Equal(23, bands.GetProperty("age").GetProperty("green").GetDouble());
        Assert.Equal(30, bands.GetProperty("age").GetProperty("red").GetDouble());

        // The sheet's indices: ICO's eight weights, ER = 0.4 IPO + 0.6 IVO (its parts added up).
        double Weight(string index, string metric) => section.GetProperty("derived").GetProperty(index).GetProperty("parts").GetProperty(metric).GetDouble();
        Assert.Equal(8, section.GetProperty("derived").GetProperty("ico").GetProperty("parts").EnumerateObject().Count());
        Assert.Equal(5, Weight("ico", "chancesCreatedPer90"));
        Assert.Equal(0.4 * Weight("ipo", "goalsPer90") + 0.6 * Weight("ivo", "goalsPer90"), Weight("er", "goalsPer90"), 9);
        Assert.Equal(0.4 * Weight("ipo", "nonPenaltyExpectedGoalsPer90"), Weight("er", "nonPenaltyExpectedGoalsPer90"), 9);
        Assert.Equal(0.6 * Weight("ivo", "shotsPer90"), Weight("er", "shotsPer90"), 9);
        Assert.Equal(0.4 * Weight("ipo", "shotsOnTargetPer90") + 0.6 * Weight("ivo", "shotsOnTargetPer90"), Weight("er", "shotsOnTargetPer90"), 9);

        // The position groups of the views are real ones, and wingers and strikers share the tab.
        var groups = section.GetProperty("views").EnumerateObject().SelectMany(v => v.Value.GetProperty("positionGroups").EnumerateArray()).Select(g => g.GetString()!);
        Assert.All(groups, g => Assert.True(Enum.TryParse<PositionGroup>(g, out _), g));
        Assert.Equal(["ST", "W"], section.GetProperty("views").GetProperty("fw").GetProperty("positionGroups").EnumerateArray().Select(g => g.GetString()));
    }

    // ---- the scouted list's table

    [Fact]
    public void The_scouted_list_is_written_as_a_table_of_the_columns_with_the_groups_they_need()
    {
        var plan = ScoutedPlayerTables.Plan("csv", ["name", "age", "wage", Tackles, "attr.Passing", "defensiveActionsPer90"]).Value!;

        Assert.Equal(OutputFormat.Csv, plan.Format);
        Assert.True(plan.IncludeAttributes);
        Assert.Contains("Defending", plan.StatGroups);
        Assert.Equal(Enum.GetNames<PlayerStatGroup>().Order(), plan.StatGroups.Order());

        var list = new ScoutedPlayerList
        {
            Players =
            [
                new ScoutedPlayer
                {
                    Id = 7, Name = "Alvo, Um", Age = 19, Wage = "10K p/m", StatGroups = Detail(1000, (Tackles, 2.5)),
                    Attributes = [Attr("Passing", 11, 14)]
                },
                new ScoutedPlayer { Id = 8, Name = "Sem dados" }
            ]
        };

        var table = plan.Build(list);

        Assert.Equal(["name", "age", "wage", Tackles, "attr.Passing", "defensiveActionsPer90"], table.Columns);
        Assert.Equal(["Alvo, Um", 19, "10K p/m", 2.5, 12.5, null], table.Rows[0]);
        Assert.Equal(["Sem dados", null, null, null, null, null], table.Rows[1]);
    }

    [Fact]
    public void A_table_of_usage_columns_alone_still_reads_a_stat_group_so_the_season_numbers_come()
    {
        Assert.NotEmpty(ScoutedPlayerTables.Plan("table", ["name", "minutes", "appearances", "rating"]).Value!.StatGroups);
        Assert.Empty(ScoutedPlayerTables.Plan("table", ["name", "age"]).Value!.StatGroups);
    }

    [Fact]
    public void The_scouted_plan_defaults_validates_and_leaves_json_alone()
    {
        Assert.Null(ScoutedPlayerTables.Plan(null, null).Value);
        Assert.Null(ScoutedPlayerTables.Plan("json", null).Value);
        Assert.True(ScoutedPlayerTables.Plan("json", ["name"]).IsFailed);
        Assert.True(ScoutedPlayerTables.Plan("html", null).IsFailed);
        Assert.True(ScoutedPlayerTables.Plan("table", ["nope"]).IsFailed);

        var plan = ScoutedPlayerTables.Plan("table", null).Value!;
        Assert.Equal(["id", "name", "age", "club", "positions", "grade", "wage", "value"], plan.Columns.Select(c => c.Key));
        Assert.Empty(plan.StatGroups);
    }

    // ---- derived: a weighted sum of metrics, defined by the request (the server holds no index)

    [Fact]
    public async Task The_allan_effort_heuristic_warns_when_it_is_only_a_column()
    {
        Squad(Five());

        var report = await Ok(Q(new() { [Tackles] = 1 }, format: "table", columns: ["name", "allanEffortScore"]));

        Assert.Contains(PercentileMetrics.AllanEffortWarning, report.Warnings);
    }

    [Fact]
    public async Task A_derived_metric_is_the_weighted_sum_the_request_defines_and_scores_like_any_component()
    {
        Squad(Five());

        // tackles 1..5, interceptions 1..5: 1 x tackles + 2 x interceptions = 3, 6, 9, 12, 15.
        var report = await Ok(Q(
            new() { ["Duo"] = 1 }, derived: new() { ["Duo"] = new() { [Tackles] = 1, [Interceptions] = 2 } }, format: "table",
            columns: ["name", "Duo", "score"]));

        Assert.Equal(["name", "Duo", "score"], report.Table!.Columns);
        Assert.Equal(["Player 5", 15.0, 90.0], report.Table.Rows[0]);
        Assert.Equal(["Player 1", 3.0, 10.0], report.Table.Rows[4]);
        Assert.Equal("metric", report.Profile.Single().Kind);
    }

    [Fact]
    public async Task A_derived_weight_may_be_negative_and_a_derived_can_be_a_column_without_being_in_the_profile()
    {
        Squad(Five());

        // Possession lost 5..1 minus 2 x tackles 1..5: 3, 0, -3, -6, -9 (the sign comes from the request).
        var report = await Ok(Q(
            new() { [Tackles] = 1 }, derived: new() { ["Net"] = new() { [Lost] = 1, [Tackles] = -2 } }, format: "table", columns: ["name", "Net"]));

        Assert.Equal(["Player 5", -9.0], report.Table!.Rows[0]);
        Assert.Equal(["Player 1", 3.0], report.Table.Rows[4]);
    }

    [Fact]
    public async Task A_derived_player_without_a_part_has_no_value_and_is_not_scored_zero()
    {
        var players = Five();
        players[2] = Pl(3, 1500, 6.5, PitchPosition.DC, (Tackles, 3));
        Squad(players);

        var report = await Ok(Q(
            new() { ["Duo"] = 1, [Tackles] = 1 }, derived: new() { ["Duo"] = new() { [Tackles] = 1, [Interceptions] = 1 } }));

        var three = By(report, 3);
        Assert.Equal(["Duo"], three.Missing);
        Assert.True(three.Coverage < 1);
        Assert.NotNull(three.Score);
    }

    [Fact]
    public async Task A_derived_metric_can_be_inverted_capped_and_floored_like_a_catalogue_one()
    {
        Squad(Five());

        var report = await Ok(Q(
            new() { ["Duo"] = 1 }, derived: new() { ["Duo"] = new() { [Tackles] = 1, [Interceptions] = 2 } }, normalization: "cap",
            caps: new() { ["Duo"] = 20 }, floors: new() { ["Duo"] = 0 }));

        Assert.Equal(75, By(report, 5).Score);

        var inverted = await Ok(Q(
            new() { ["Duo"] = 1 }, derived: new() { ["Duo"] = new() { [Tackles] = 1, [Interceptions] = 2 } }, invert: ["Duo"]));

        Assert.Equal(90, By(inverted, 1).Score);
    }

    // ---- price columns, ratios and the budget cut (cost-benefit)

    // Five players, tackles 1..5; the value range "<i*10>K R$ - <i*10+10>K R$" so the middle is i*10+5 thousand, and a weekly wage of i * 1000.
    private static List<Player> Priced()
    {
        var players = Five();

        foreach (var player in players)
        {
            player.Contract = new PlayerContract
            {
                Value = $"{player.Id * 10}K R$ - {player.Id * 10 + 10}K R$",
                Wage = new MoneyValue { Amount = player.Id * 1000, Display = "x" }
            };
        }

        return players;
    }

    [Theory]
    [InlineData("40K € - 55K €", 40000, 55000)]
    [InlineData("7,76M € - 9,21M €", 7760000, 9210000)]
    [InlineData("10m R$ - 25m R$", 10000, 25000)]
    [InlineData("0 €", 0, 0)]
    [InlineData("165.000 R$", 165000, 165000)]
    [InlineData("1,5 mil R$ - 2 mil R$", 1500, 2000)]
    [InlineData("2,5B R$", 2500000000, 2500000000)]
    [InlineData("1.500m R$", 1500000, 1500000)]
    [InlineData("10m R$ \u2013 25m R$", 10000, 25000)]
    [InlineData("10m R$-25m R$", 10000, 25000)]
    [InlineData("10m R$ \u2014 25m R$", 10000, 25000)]
    public void The_value_text_is_read_as_a_range_of_numbers(string text, double min, double max)
    {
        Assert.Equal((min, max), PlayerPrice.ParseRange(text));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("N/D")]
    [InlineData("-")]
    [InlineData("10 mi R$")]
    [InlineData("1,2 bi R$")]
    [InlineData("1,500M R$")]
    [InlineData("10m R$ - 25m R$ - 30m R$")]
    [InlineData("10m R$ - muito")]
    public void A_value_text_without_numbers_has_no_range(string? text)
    {
        Assert.Null(PlayerPrice.ParseRange(text));
    }

    [Fact]
    public async Task Value_and_wage_are_numeric_columns_with_a_percentile_where_cheaper_is_better()
    {
        Squad(Priced());

        var report = await Ok(Q(
            new() { [Tackles] = 1 }, format: "table", columns: ["name", "valueMin", "valueMax", "valueMid", "wageAmount"], columnPercentiles: true));

        var columns = report.Table!.Columns;
        var five = report.Table.Rows.Single(r => (string?)r[0] == "Player 5");
        var one = report.Table.Rows.Single(r => (string?)r[0] == "Player 1");

        Assert.Equal(50000.0, five[columns.IndexOf("valueMin")]);
        Assert.Equal(60000.0, five[columns.IndexOf("valueMax")]);
        Assert.Equal(55000.0, five[columns.IndexOf("valueMid")]);
        Assert.Equal(5000.0, five[columns.IndexOf("wageAmount")]);
        Assert.Equal(10.0, five[columns.IndexOf("valueMid.pct")]);
        Assert.Equal(90.0, one[columns.IndexOf("wageAmount.pct")]);
    }

    [Fact]
    public async Task A_ratio_is_a_metric_over_a_price_and_a_column_with_a_percentile()
    {
        Squad(Priced());

        // Tackles 1..5 over the middle of the value (15, 25, ..., 55 thousand), per million.
        var report = await Ok(Q(
            new() { ["Bang"] = 1 }, ratios: new() { ["Bang"] = $"{Tackles}/valueMid*1000000" }, format: "table",
            columns: ["name", "Bang"], columnPercentiles: true));

        var one = report.Table!.Rows.Single(r => (string?)r[0] == "Player 1");
        Assert.Equal(1 / 15000.0 * 1000000, Convert.ToDouble(one[1]), 2);
        Assert.Contains("Bang.pct", report.Table.Columns);

        // 1/15, 2/25, 3/35, 4/45, 5/55 grow, so the last is the best value for money: more is better when a metric is over a price.
        Assert.Equal("Player 5", report.Table.Rows[0][0]);
        Assert.False(report.Profile.Single().LowerIsBetter);
    }

    [Fact]
    public async Task A_ratio_can_use_a_derived_metric_and_a_price_inverted_by_the_direction_of_its_parts()
    {
        Squad(Priced());

        var derived = new Dictionary<string, Dictionary<string, double>> { ["Duo"] = new() { [Tackles] = 1, [Interceptions] = 2 } };
        var report = await Ok(Q(new() { ["Duo"] = 1 }, derived: derived, ratios: new() { ["Cost"] = "valueMid/Duo" }, format: "table", columns: ["name", "Cost"], columnPercentiles: true));

        // Value over performance (3, 6, 9, 12, 15 points): a price over a metric, so less is better: the cheapest per point has the top percentile.
        var five = report.Table!.Rows.Single(r => (string?)r[0] == "Player 5");
        Assert.Equal(55000 / 15.0, Convert.ToDouble(five[1]), 3);
        Assert.Equal(90.0, five[report.Table.Columns.IndexOf("Cost.pct")]);
    }

    [Fact]
    public async Task A_ratio_with_a_zero_denominator_or_a_missing_part_has_no_value()
    {
        var players = Priced();
        players[0].Contract!.Wage = new MoneyValue { Amount = 0 };
        players[1].Contract = null;
        Squad(players);

        var report = await Ok(Q(new() { [Tackles] = 1 }, ratios: new() { ["Per"] = $"{Tackles}/wageAmount" }, format: "table", columns: ["name", "Per"]));

        Assert.Null(report.Table!.Rows.Single(r => (string?)r[0] == "Player 1")[1]);
        Assert.Null(report.Table.Rows.Single(r => (string?)r[0] == "Player 2")[1]);
        Assert.NotNull(report.Table.Rows.Single(r => (string?)r[0] == "Player 3")[1]);
    }

    [Theory]
    [InlineData("Bad", "tacklesCompletedPer90")]
    [InlineData("Bad", "nope/valueMid")]
    [InlineData("Bad", "tacklesCompletedPer90/valueMid*0")]
    [InlineData("Bad", "tacklesCompletedPer90/valueMid*-1")]
    [InlineData("Bad", "tacklesCompletedPer90/valueMid/blocksPer90")]
    [InlineData("score", "tacklesCompletedPer90/valueMid")]
    [InlineData("valueMid", "tacklesCompletedPer90/blocksPer90")]
    [InlineData("a b", "tacklesCompletedPer90/valueMid")]
    public async Task A_ratio_needs_a_free_name_and_two_known_metrics(string name, string expression)
    {
        Squad(Priced());

        var result = await _service.GetScoresAsync(Q(new() { [Tackles] = 1 }, ratios: new() { [name] = expression }));

        Assert.True(result.HasError<ValidationError>());
    }

    [Fact]
    public async Task A_price_is_a_metric_a_derived_metric_and_the_profile_can_use()
    {
        Squad(Priced());

        var report = await Ok(Q(
            new() { ["wageAmount"] = 1 }, derived: new() { ["Mix"] = new() { [Tackles] = 1, ["valueMid"] = -0.0001 } }, format: "table", columns: ["name", "Mix"]));

        Assert.Equal("Player 1", report.Table!.Rows[0][0]);
        Assert.True(report.Profile.Single().LowerIsBetter);
    }

    [Fact]
    public async Task The_budget_cuts_players_dearer_than_maxValue_or_maxWage_and_keeps_those_with_no_price()
    {
        var players = Priced();
        players[4].Contract = null;
        Squad(players);

        var byValue = await _service.GetScoresAsync(Q(new() { [Tackles] = 1 }) with { MaxValue = 36000 });
        Assert.True(byValue.IsSuccess);
        Assert.Equal([1, 2, 3, 5], byValue.Value.Players.Select(p => p.PlayerId).Order());

        var byWage = await _service.GetScoresAsync(Q(new() { [Tackles] = 1 }) with { MaxWage = 2000 });
        Assert.Equal([1, 2, 5], byWage.Value.Players.Select(p => p.PlayerId).Order());
        Assert.Equal(3, byWage.Value.PoolSize);

        Assert.True((await _service.GetScoresAsync(Q(new() { [Tackles] = 1 }) with { MaxValue = -1 })).HasError<ValidationError>());
        var wage = await _service.GetScoresAsync(Q(new() { [Tackles] = 1 }) with { MaxWage = -1 });
        Assert.Contains(wage.Errors.OfType<ValidationError>(), e => e.PropertyName == "maxWage");

        // The player with no price is kept, and the answer says so.
        Assert.Contains(byValue.Value.Warnings, w => w.StartsWith("1 player(s) in the pool have no value/wage read and were kept", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_player_asked_for_by_id_and_cut_by_the_budget_is_listed_with_the_reason()
    {
        Squad(Priced());

        var result = await _service.GetScoresAsync(Q(new() { [Tackles] = 1 }, players: [1, 5]) with { MaxValue = 36000 });

        Assert.True(result.IsSuccess);
        Assert.Contains("maxValue", By(result.Value, 5).Excluded);
        Assert.Null(By(result.Value, 1).Excluded);
    }

    [Fact]
    public async Task The_value_and_wage_of_a_scouted_player_stand_in_for_his_contract()
    {
        var scouted = Enumerable.Range(1, 5).Select(i => new ScoutedPlayer
        {
            Id = i,
            Name = $"Alvo {i}",
            Age = 20 + i,
            Value = $"{i}M € - {i + 1}M €",
            MinWage = new MoneyValue { Amount = i * 500 },
            StatGroups = Detail(1500, (Tackles, i))
        }).ToList();
        _scouting.GetPlayersAsync(
                Arg.Any<ScoutingSource>(), Arg.Any<int?>(), Arg.Any<FocusPool>(), Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<int?>(),
                Arg.Any<IReadOnlyCollection<string>?>(), Arg.Any<int?>(), Arg.Any<string?>(), Arg.Any<int?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(new ScoutedPlayerList { Players = scouted, Total = 5 }));

        var report = await Ok(Q(new() { [Tackles] = 1 }, pool: "shortlist", format: "table", columns: ["name", "valueMid", "wageAmount"]));

        var three = report.Table!.Rows.Single(r => (string?)r[0] == "Alvo 3");
        Assert.Equal(3500000.0, three[1]);
        Assert.Equal(1500.0, three[2]);
    }

    [Theory]
    [InlineData("Duo", "nope", 1)]
    [InlineData("Duo", Tackles, 0)]
    [InlineData("Duo", "attr.Passing", 1)]
    [InlineData("Duo", "rating", 1)]
    [InlineData(Tackles, Interceptions, 1)]
    [InlineData("a+b", Interceptions, 1)]
    [InlineData("a b", Interceptions, 1)]
    [InlineData("score", Interceptions, 1)]
    [InlineData("attr.X", Interceptions, 1)]
    public async Task A_derived_metric_must_have_a_free_name_and_real_catalogue_metrics_with_weights_not_zero(string name, string metric, double weight)
    {
        Squad(Five());

        var result = await _service.GetScoresAsync(Q(new() { [Tackles] = 1 }, derived: new() { [name] = new() { [metric] = weight } }));

        Assert.True(result.HasError<ValidationError>());
    }

    [Fact]
    public async Task A_derived_metric_needs_at_least_one_part_and_is_limited_in_number()
    {
        Squad(Five());

        Assert.True((await _service.GetScoresAsync(Q(new() { [Tackles] = 1 }, derived: new() { ["Empty"] = new() }))).HasError<ValidationError>());

        var many = Enumerable.Range(0, FunctionScoresService.MaxDerived + 1).ToDictionary(i => $"D{i}", _ => new Dictionary<string, double> { [Tackles] = 1 });
        Assert.True((await _service.GetScoresAsync(Q(new() { [Tackles] = 1 }, derived: many))).HasError<ValidationError>());
    }

    [Fact]
    public async Task A_derived_metric_brings_the_stat_groups_of_its_parts_to_the_read()
    {
        Squad(Five());

        await Ok(Q(new() { ["Duo"] = 1 }, derived: new() { ["Duo"] = new() { [Tackles] = 1, ["shotsPer90"] = 1 } }));

        await _squad.Received().GetSquadAsync(
            Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<bool>(), Arg.Is<IReadOnlyCollection<string>?>(g => g != null && g.Contains("defending") && g.Contains("shooting")),
            Arg.Any<IReadOnlyCollection<int>?>(), Arg.Any<IReadOnlyCollection<string>?>(), Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    // ---- column percentiles: the sheet's colour scale (a place in the pool), one column per column

    [Fact]
    public async Task Column_percentiles_add_a_pct_column_after_each_numeric_column_over_the_whole_scored_pool()
    {
        Squad(Five());

        // Listed: the best 2; the percentile is over all 5 (the pool), never over the listed rows.
        var report = await Ok(Q(
            new() { [Tackles] = 1 }, format: "table", columns: ["name", Tackles, "age", "rating"], limit: 2, columnPercentiles: true));

        Assert.Equal(["name", Tackles, $"{Tackles}.pct", "age", "rating", "rating.pct"], report.Table!.Columns);
        Assert.Equal(2, report.Table.Rows.Count);
        Assert.Equal(["Player 5", 5.0, 90.0, 25, 7.5, 90.0], report.Table.Rows[0]);
        Assert.Equal(["Player 4", 4.0, 70.0, 24, 7.0, 70.0], report.Table.Rows[1]);
    }

    [Fact]
    public async Task Column_percentiles_flip_where_less_is_better_and_for_inverted_keys()
    {
        Squad(Five());

        // Possession lost is 5..1 and less is better: the player who loses it once is the best of the five. The player with the
        // most interceptions is the worst once they're inverted (the key needn't be in the profile when it's a column).
        var report = await Ok(Q(
            new() { [Tackles] = 1 }, format: "table", columns: ["name", Lost, Interceptions], columnPercentiles: true, invert: [Interceptions]));

        var five = report.Table!.Rows.Single(r => (string)r[0]! == "Player 5");
        Assert.Equal(["Player 5", 1.0, 90.0, 5.0, 10.0], five);
    }

    [Fact]
    public async Task An_inverted_key_that_is_neither_in_the_profile_nor_a_column_is_still_refused()
    {
        Squad(Five());

        Assert.True((await _service.GetScoresAsync(Q(new() { [Tackles] = 1 }, invert: [Interceptions]))).HasError<ValidationError>());
        Assert.True((await _service.GetScoresAsync(Q(new() { [Tackles] = 1 }, format: "table", columns: ["name"], columnPercentiles: true, invert: [Interceptions]))).HasError<ValidationError>());
    }

    [Fact]
    public async Task Column_percentiles_cover_derived_columns_and_attributes_and_leave_missing_values_empty()
    {
        var players = Five();
        players[4].Attributes = [Attr("Passing", 10, 10)];
        players[0].Attributes = [Attr("Passing", 20, 20)];
        Squad(players);

        var report = await Ok(Q(
            new() { [Tackles] = 1 }, derived: new() { ["Duo"] = new() { [Tackles] = 1, [Interceptions] = 1 } }, format: "table",
            columns: ["name", "Duo", "attr.Passing"], columnPercentiles: true));

        Assert.Equal(["name", "Duo", "Duo.pct", "attr.Passing", "attr.Passing.pct"], report.Table!.Columns);
        var five = report.Table.Rows.Single(r => (string)r[0]! == "Player 5");
        Assert.Equal(["Player 5", 10.0, 90.0, 10.0, 25.0], five);
        Assert.Null(report.Table.Rows.Single(r => (string)r[0]! == "Player 3")[4]);
    }

    [Fact]
    public async Task Column_percentiles_follow_the_minutes_cut_of_the_pool_and_reach_the_csv()
    {
        var players = Five();
        players.Add(Pl(6, 100, 9, PitchPosition.DC, (Tackles, 50)));
        Squad(players);

        // The sixth has 100 minutes (under the 900 default): not in the pool, so he doesn't move the others' percentiles.
        var report = await Ok(Q(new() { [Tackles] = 1 }, format: "csv", columns: ["name", Tackles], columnPercentiles: true));

        Assert.Equal(["name", Tackles, $"{Tackles}.pct"], report.Table!.Columns);
        Assert.Equal(["Player 5", 5.0, 90.0], report.Table.Rows[0]);
        Assert.StartsWith($"name;{Tackles};{Tackles}.pct\n", PlayerTableCsv.Write(report.Table));
    }

    [Fact]
    public async Task Column_percentiles_need_a_table_or_csv()
    {
        Squad(Five());

        Assert.True((await _service.GetScoresAsync(Q(new() { [Tackles] = 1 }, columnPercentiles: true))).HasError<ValidationError>());
    }

    [Fact]
    public void A_stat_added_to_the_catalogue_is_a_column_and_a_profile_key_without_a_list()
    {
        // Every per-90 or percentage stat of the domain resolves as a column.
        var keys = PlayerStatKeys.Names.SelectMany(g => g.Value).Where(n => PlayerStatKeys.Resolve(n)!.IsRate).ToList();

        Assert.NotEmpty(keys);
        Assert.True(PlayerColumns.Resolve(keys.Take(PlayerColumns.MaxColumns).ToList(), withScores: false).IsSuccess);
        Assert.All(keys, key => Assert.NotNull(PercentileMetrics.Resolve(key)));
    }
}
