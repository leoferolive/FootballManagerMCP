using FootballManager.Application.Services;
using FootballManager.Domain.Players;

namespace FootballManager.Tests;

// The composites of the percentile catalogue added for the Moneyball spreadsheets (combined actions and their rates, the
// team shares, the Allan effort score, the non-penalty conversion). The numbers are made up; each expectation is worked
// out by hand in the comment above it.
public class PercentileCompositesTests
{
    private static PeerPlayer Peer(int id, int team, int minutes, double? distanceKmPer90, params (string Stat, double Value)[] stats)
    {
        var detail = new PlayerSeasonDetail { Usage = new PlayerUsage { Minutes = minutes, Detailed = true, DistanceKmPer90 = distanceKmPer90 } };

        foreach (var (stat, value) in stats)
        {
            var key = PlayerStatKeys.Resolve(stat)!;

            if (!detail.Groups.TryGetValue(key.Group!.Value, out var values))
            {
                detail.Groups[key.Group.Value] = values = [];
            }

            values[key.Name] = value;
        }

        return new PeerPlayer(id, $"Player {id}", team, $"Club {team}", [PositionGroup.CM], PositionGroup.CM, minutes, detail);
    }

    private static readonly (string, double)[] Stats =
    [
        ("PassesAttemptedPer90", 50), ("PassesCompletedPer90", 40), ("CrossAttemptsPer90", 4), ("CrossesCompletedPer90", 1),
        ("ShotsPer90", 2), ("ProgressivePassesPer90", 6), ("OpenPlayKeyPassesPer90", 1.5), ("TacklesAttemptedPer90", 3),
        ("BlocksPer90", 0.5), ("ClearancesPer90", 2), ("InterceptionsPer90", 2.5), ("PressuresAttemptedPer90", 10),
        ("PressuresCompletedPer90", 4), ("TacklesCompletedPer90", 2), ("KeyTacklesPer90", 0.05), ("GoalMistakes", 1),
        ("GoalsPer90", 0.5), ("PenaltiesTaken", 2), ("PenaltiesScored", 1)
    ];

    private static double? Value(string key, PeerPlayer player, PeerPool? pool = null)
    {
        return PercentileMetrics.Resolve(key)!.Value(player, pool ?? new PeerPool("Liga", null, 1, [player]));
    }

    [Fact]
    public void The_combined_actions_add_what_the_player_does_per_90()
    {
        var player = Peer(1, 1, 1800, 11, Stats);

        // 50 passes + 4 crosses + 2 shots; 3 tackles attempted + 0.5 blocks + 2 clearances + 2.5 interceptions.
        Assert.Equal(56, Value("combinedAttackingActionsPer90", player));
        Assert.Equal(8, Value("combinedDefensiveActionsPer90", player));
    }

    [Fact]
    public void The_rates_are_fractions_of_the_combined_attacking_actions()
    {
        var player = Peer(1, 1, 1800, 11, Stats);

        Assert.Equal(6 / 56.0, Value("progressionRate", player)!.Value, 9);
        Assert.Equal(1.5 / 56, Value("keyPassRate", player)!.Value, 9);
        Assert.Equal(1 / 56.0, Value("crossCompletedRate", player)!.Value, 9);
        Assert.Equal(2 / 56.0, Value("shotRate", player)!.Value, 9);

        // Boring: completed 40 - 6 progressive - 1.5 key = 32.5. Bad: 50 - 40 passes lost + 4 - 1 crosses lost = 13.
        Assert.Equal(32.5 / 56, Value("boringPassRate", player)!.Value, 9);
        Assert.Equal(13 / 56.0, Value("badPassRate", player)!.Value, 9);
        Assert.True(PercentileMetrics.Resolve("badPassRate")!.LowerIsBetter);
        Assert.False(PercentileMetrics.Resolve("boringPassRate")!.LowerIsBetter);
    }

    [Fact]
    public void A_rate_needs_every_part_and_some_attacking_actions()
    {
        var withoutPasses = Peer(1, 1, 1800, 11, Stats.Where(s => s.Item1 != "PassesAttemptedPer90").ToArray());
        var idle = Peer(2, 1, 1800, 11, ("PassesAttemptedPer90", 0), ("PassesCompletedPer90", 0), ("CrossAttemptsPer90", 0), ("ShotsPer90", 0),
            ("ProgressivePassesPer90", 0));

        Assert.Null(Value("combinedAttackingActionsPer90", withoutPasses));
        Assert.Null(Value("progressionRate", withoutPasses));
        Assert.Null(Value("progressionRate", idle));
    }

    [Fact]
    public void The_shares_are_the_players_per_90_over_the_teams_actions_in_a_match()
    {
        var player = Peer(1, 1, 1800, 11, Stats);
        var mate = Peer(2, 1, 1800, 11, ("PassesAttemptedPer90", 34), ("CrossAttemptsPer90", 4), ("ShotsPer90", 2), ("TacklesAttemptedPer90", 1),
            ("BlocksPer90", 1), ("ClearancesPer90", 1), ("InterceptionsPer90", 1));
        var other = Peer(3, 2, 1800, 11, Stats);
        var pool = new PeerPool("Liga", null, 2, [player, mate, other]);

        // Season totals 56 x 20 + 40 x 20 = 1920 over the 40 player-games of 90 minutes = 3 600 / 990 matches: 528 a match.
        Assert.Equal(56 / 528.0, Value("attackingActionShare", player, pool)!.Value, 9);

        // 8 x 20 + 4 x 20 = 240 over 3.636 matches = 66.
        Assert.Equal(8 / 66.0, Value("defensiveActionShare", player, pool)!.Value, 9);

        // A team the pool doesn't have has no share.
        Assert.Null(Value("attackingActionShare", player with { TeamId = 9 }, pool));
        Assert.Contains("attackingActionShare", PercentileMetrics.TeamContextNames);
        Assert.True(PercentileMetrics.NeedsTeam("defensiveActionShare"));
        Assert.False(PercentileMetrics.NeedsTeam("progressionRate"));
    }

    [Fact]
    public void The_allan_effort_score_is_the_sheets_formula_on_season_totals_and_the_distance_per_90()
    {
        var player = Peer(1, 1, 1800, 11, Stats);

        // 20 matches. Totals: distance 220 km /100x10 = 22, pressures 200 /100x10 = 20, completed 80 /50x10 = 16, tackles won 40 x10 = 400,
        // key tackles 0.05 x 20 = 1 /0.1x10 = 100. Rate: 11 km per 90 /12x10 = 9.167. Minus 1 goal mistake x10.
        Assert.Equal(22 + (11 / 12.0 * 10) + 20 + 16 + 400 + 100 - 10, Value("allanEffortScore", player)!.Value, 9);

        // Twice the minutes at the same rates: every total doubles, the distance rate doesn't.
        var twice = Peer(1, 1, 3600, 11, Stats);
        Assert.Equal(44 + (11 / 12.0 * 10) + 40 + 32 + 800 + 200 - 10, Value("allanEffortScore", twice)!.Value, 9);

        Assert.Null(Value("allanEffortScore", Peer(1, 1, 1800, null, Stats)));
    }

    [Fact]
    public void The_allan_effort_score_reproduces_a_row_of_the_sheet_with_its_totals_turned_into_rates()
    {
        // A row of the Box-To-Box tab (names left out): 719.1 km over 58.4 games, 361 pressures of which 86 completed, 60 tackles won,
        // 6 key tackles and no goal mistake; the sheet's cached score is 1335.48 (71.91 + 10.26 + 36.1 + 17.2 + 600 + 600).
        const double games = 58.4;
        var player = Peer(
            1, 1, (int)(games * 90), 719.1 / games,
            ("PressuresAttemptedPer90", 361 / games), ("PressuresCompletedPer90", 86 / games), ("TacklesCompletedPer90", 60 / games),
            ("KeyTacklesPer90", 6 / games), ("GoalMistakes", 0));

        Assert.Equal(1335.48, Value("allanEffortScore", player)!.Value, 1);
    }

    [Fact]
    public void The_aerial_dominance_index_is_the_header_percentage_times_the_root_of_the_headers_won_per_90()
    {
        var player = Peer(1, 1, 1800, 11, ("HeaderCompletionPercentage", 60), ("HeadersCompletedPer90", 4));

        // 0.6 x sqrt(4) = 1.2 (the Zagueiros tab: (won / attempted) x sqrt(won per 90)).
        Assert.Equal(1.2, Value("aerialDominanceIndex", player)!.Value, 9);
        Assert.Null(Value("aerialDominanceIndex", Peer(1, 1, 1800, 11, ("HeadersCompletedPer90", 4))));
    }

    [Fact]
    public void The_tackle_success_with_fouls_counts_the_fouls_in_the_attempts_as_the_sheet_does()
    {
        var player = Peer(1, 1, 1800, 11, ("TacklesCompletedPer90", 2), ("TacklesAttemptedPer90", 3), ("FoulsPer90", 1));

        // 2 / (3 + 1) = 50 %, as a percentage like the game's own.
        Assert.Equal(50, Value("tackleSuccessWithFouls", player)!.Value, 9);
        Assert.Null(Value("tackleSuccessWithFouls", Peer(1, 1, 1800, 11, ("TacklesCompletedPer90", 0), ("TacklesAttemptedPer90", 0), ("FoulsPer90", 0))));
    }

    [Fact]
    public void The_non_penalty_conversion_leaves_the_penalties_out_of_goals_and_shots()
    {
        var player = Peer(1, 1, 1800, 11, ("GoalsPer90", 0.5), ("ShotsPer90", 2), ("PenaltiesTaken", 2), ("PenaltiesScored", 1));

        // 10 goals - 1 penalty = 9 over 40 shots - 2 penalties = 38.
        Assert.Equal(9 / 38.0, Value("nonPenaltyConversion", player)!.Value, 9);
        Assert.Null(Value("nonPenaltyConversion", Peer(2, 1, 1800, 11, ("GoalsPer90", 0.1), ("ShotsPer90", 0.1), ("PenaltiesTaken", 2), ("PenaltiesScored", 2))));
    }

    [Fact]
    public void The_non_penalty_conversion_takes_the_shot_total_the_game_counted_over_the_rate()
    {
        // The rate gives back 40 shots, the game counted 44: 9 goals over 44 - 2 penalties = 42.
        var player = Peer(1, 1, 1800, 11, ("GoalsPer90", 0.5), ("ShotsPer90", 2), ("ShotAttempts", 44), ("PenaltiesTaken", 2), ("PenaltiesScored", 1));

        Assert.Equal(9 / 42.0, Value("nonPenaltyConversion", player)!.Value, 9);
    }

    [Fact]
    public void Shots_that_were_all_penalties_leave_no_conversion_whatever_the_rounding()
    {
        // 900 minutes = 10 games: 3 goals and 3 shots over 900 minutes as the mapper gives them, 3 / 900 x 90, which x 10 is 3.0000000000000004.
        var rate = 3.0 / 900 * 90;
        var player = Peer(1, 1, 900, 11, ("GoalsPer90", rate), ("ShotsPer90", rate), ("PenaltiesTaken", 3), ("PenaltiesScored", 3));

        Assert.Null(Value("nonPenaltyConversion", player));
    }

    [Fact]
    public void The_allan_effort_score_comes_with_a_warning_that_it_is_a_heuristic()
    {
        var asked = new[] { PercentileMetrics.Resolve("allanEffortScore")! };

        Assert.True(PercentileMetrics.AsksForAllanEffort(asked));
        Assert.False(PercentileMetrics.AsksForAllanEffort([PercentileMetrics.Resolve("effortPer90")!]));
        Assert.False(PercentileMetrics.AsksForAllanEffort(null));
        Assert.Contains("heuristic", PercentileMetrics.AllanEffortWarning);
        Assert.Contains("totals", PercentileMetrics.AllanEffortWarning);
    }

    [Fact]
    public void Every_new_composite_and_stat_is_in_the_catalogue_and_ranks_in_the_right_direction()
    {
        foreach (var name in new[]
                 {
                     "combinedAttackingActionsPer90", "combinedDefensiveActionsPer90", "progressionRate", "keyPassRate", "crossCompletedRate",
                     "shotRate", "boringPassRate", "badPassRate", "attackingActionShare", "defensiveActionShare", "allanEffortScore", "nonPenaltyConversion", "aerialDominanceIndex", "tackleSuccessWithFouls"
                 })
        {
            Assert.Contains(name, PercentileMetrics.CompositeNames);
            Assert.NotNull(PercentileMetrics.Resolve(name));
        }

        // The new stats are ranked when they're rates, and refused when they're season totals.
        foreach (var name in new[] { "tacklesAttemptedPer90", "shotsOnTargetPercentage", "passesAttemptedPer90", "passCompletionPercentage", "openPlayCrossesCompletedPer90", "yellowCardsPer90" })
        {
            Assert.NotNull(PercentileMetrics.Resolve(name));
        }

        foreach (var name in new[] { "yellowCards", "penaltiesTaken", "passesAttempted", "goalsOutsideBox", "penaltiesFaced", "usage.heightCm" })
        {
            Assert.Null(PercentileMetrics.Resolve(name));
        }

        Assert.True(PercentileMetrics.Resolve("yellowCardsPer90")!.LowerIsBetter);
        Assert.True(PercentileMetrics.Resolve("offsidesPer90")!.LowerIsBetter);
    }
}
