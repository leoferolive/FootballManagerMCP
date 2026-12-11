using FootballManager.Domain.Players;

namespace FootballManager.Application.Services;

/// <summary>One thing a player is ranked in: a stat of the game's, or a composite worked out from several.</summary>
/// <param name="Parts">For a metric the caller defined as a weighted sum of others (a derived one): the metrics it adds up, which say what a read must bring.</param>
internal sealed record MetricSpec(string Key, string Group, bool LowerIsBetter, Func<PeerPlayer, PeerPool, double?> Value, IReadOnlyList<MetricSpec>? Parts = null);

/// <summary>
/// What can be ranked: the stats of <see cref="PlayerStatKeys"/> (not the usage numbers) and a handful of composites with
/// fixed formulas, and the sets each position group is ranked in by default. Which stats have less as better is
/// <see cref="PlayerStatKeys.LowerIsBetter"/>.
/// </summary>
internal static class PercentileMetrics
{
    public const string CompositeGroup = "composite";
    public const string DefensiveActionsPer90 = "defensiveActionsPer90";
    public const string RelativeDefensiveActions = "relativeDefensiveActions";
    public const string EffortPer90 = "effortPer90";
    public const string GoalsMinusExpectedGoalsPer90 = "goalsMinusExpectedGoalsPer90";
    public const string CombinedAttackingActionsPer90 = "combinedAttackingActionsPer90";
    public const string CombinedDefensiveActionsPer90 = "combinedDefensiveActionsPer90";
    public const string ProgressionRate = "progressionRate";
    public const string KeyPassRate = "keyPassRate";
    public const string CrossCompletedRate = "crossCompletedRate";
    public const string ShotRate = "shotRate";
    public const string BoringPassRate = "boringPassRate";
    public const string BadPassRate = "badPassRate";
    public const string AttackingActionShare = "attackingActionShare";
    public const string DefensiveActionShare = "defensiveActionShare";
    public const string AllanEffortScore = "allanEffortScore";
    public const string NonPenaltyConversion = "nonPenaltyConversion";
    public const string AerialDominanceIndex = "aerialDominanceIndex";
    public const string TackleSuccessWithFouls = "tackleSuccessWithFouls";

    /// <summary>The group of a metric the caller defined as a weighted sum of catalogue metrics (see <see cref="Derived"/>).</summary>
    public const string DerivedGroup = "derived";

    /// <summary>The group of the price metrics (what a player costs): value and wage as numbers.</summary>
    public const string PriceGroup = "price";

    public const string ValueMin = "valueMin";
    public const string ValueMax = "valueMax";
    public const string ValueMid = "valueMid";
    public const string WageAmount = "wageAmount";

    /// <summary>
    /// What a player costs, as numbers (less is better): the low, high and middle of the game's value range (the user's currency, parsed from its
    /// text: the game gives no raw number) and the wage (raw pounds per week, as wageRaw). They need his contract.
    /// </summary>
    public static IReadOnlyList<string> PriceNames { get; } = [ValueMin, ValueMax, ValueMid, WageAmount];

    /// <summary>Whether a metric, or any part of a derived one, is a price.</summary>
    public static bool ReadsPrice(MetricSpec spec)
    {
        return Leaves(spec).Any(leaf => leaf.Group == PriceGroup);
    }

    public static IReadOnlyList<string> CompositeNames { get; } =
    [
        DefensiveActionsPer90, RelativeDefensiveActions, EffortPer90, GoalsMinusExpectedGoalsPer90,
        CombinedAttackingActionsPer90, CombinedDefensiveActionsPer90, ProgressionRate, KeyPassRate, CrossCompletedRate, ShotRate,
        BoringPassRate, BadPassRate, AttackingActionShare, DefensiveActionShare, AllanEffortScore, NonPenaltyConversion,
        AerialDominanceIndex, TackleSuccessWithFouls
    ];

    /// <summary>What the answer says when allanEffortScore is asked for.</summary>
    public const string AllanEffortWarning =
        "allanEffortScore is a heuristic from the Allan FCL spreadsheet, not a rate: it mixes season totals (distance, pressures, tackles won, key tackles) with the distance per 90, so its total terms grow with the minutes played.";

    /// <summary>Whether any of these metrics is the Allan effort score.</summary>
    public static bool AsksForAllanEffort(IEnumerable<MetricSpec>? specs)
    {
        return specs?.Any(spec => spec.Key == AllanEffortScore || AsksForAllanEffort(spec.Parts)) == true;
    }

    /// <summary>The metrics a spec reads: itself, or (for a derived one) the metrics it adds up, however deep.</summary>
    public static IEnumerable<MetricSpec> Leaves(MetricSpec spec)
    {
        return spec.Parts is { } parts ? parts.SelectMany(Leaves) : [spec];
    }

    /// <summary>The composites that need the player's whole team as context (its squad), which only a league read has.</summary>
    public static IReadOnlyList<string> TeamContextNames { get; } = [RelativeDefensiveActions, AttackingActionShare, DefensiveActionShare];

    /// <summary>Whether a key names a composite that is read against the player's team.</summary>
    public static bool NeedsTeam(string key)
    {
        return Resolve(key) is { } spec && TeamContextNames.Contains(spec.Key);
    }

    // Goals conceded and saves per 90 say as much about the defence in front of him as about him, so they are only asked
    // for by name; the save percentage is read against what the shots were worth.
    private static readonly string[] Goalkeeper = ["expectedGoalsPreventedPer90", "savePercentage", "expectedSavePercentage"];

    private static readonly string[] CentreBack =
    [
        "tacklesCompletedPer90", "interceptionsPer90", "blocksPer90", "clearancesPer90", "headersCompletedPer90",
        "headerCompletionPercentage", "progressivePassesPer90", "possessionWonPer90", "possessionLostPer90", "foulsPer90"
    ];

    private static readonly string[] FullBack =
    [
        "tacklesCompletedPer90", "interceptionsPer90", "possessionWonPer90", "progressivePassesPer90", "crossesCompletedPer90",
        "chancesCreatedPer90", "expectedAssistsPer90", "dribblesMadePer90", "possessionLostPer90", "sprintsPer90"
    ];

    private static readonly string[] DefensiveMid =
    [
        "tacklesCompletedPer90", "interceptionsPer90", "possessionWonPer90", "progressivePassesPer90", "pressuresCompletedPer90",
        "pressureSuccessPercentage", "blocksPer90", "headersCompletedPer90", "possessionLostPer90", "expectedAssistsPer90"
    ];

    private static readonly string[] CentralMid =
    [
        "progressivePassesPer90", "expectedAssistsPer90", "openPlayKeyPassesPer90", "chancesCreatedPer90", "dribblesMadePer90",
        "nonPenaltyExpectedGoalsPer90", "tacklesCompletedPer90", "possessionWonPer90", "pressuresCompletedPer90", "possessionLostPer90"
    ];

    private static readonly string[] AttackingMid =
    [
        "nonPenaltyExpectedGoalsPlusExpectedAssistsPer90", "nonPenaltyExpectedGoalsPer90", "expectedAssistsPer90",
        "openPlayKeyPassesPer90", "chancesCreatedPer90", "dribblesMadePer90", "progressivePassesPer90", "shotsOnTargetPer90",
        "pressuresCompletedPer90", "possessionLostPer90"
    ];

    private static readonly string[] Winger =
    [
        "nonPenaltyExpectedGoalsPlusExpectedAssistsPer90", "nonPenaltyExpectedGoalsPer90", "expectedAssistsPer90",
        "chancesCreatedPer90", "dribblesMadePer90", "crossesCompletedPer90", "progressivePassesPer90", "shotsPer90",
        "pressuresCompletedPer90", "possessionLostPer90"
    ];

    private static readonly string[] Striker =
    [
        "nonPenaltyExpectedGoalsPer90", "goalsPer90", "shotsPer90", "shotsOnTargetPer90", "expectedAssistsPer90",
        "dribblesMadePer90", "headersCompletedPer90", "pressuresCompletedPer90", "possessionLostPer90",
        "nonPenaltyExpectedGoalsPlusExpectedAssistsPer90"
    ];

    /// <summary>The stats a group is ranked in when none are named.</summary>
    public static IReadOnlyList<string> DefaultsFor(PositionGroup group)
    {
        return group switch
        {
            PositionGroup.GK => Goalkeeper,
            PositionGroup.CB => CentreBack,
            PositionGroup.FB => FullBack,
            PositionGroup.DM => DefensiveMid,
            PositionGroup.CM => CentralMid,
            PositionGroup.AM => AttackingMid,
            PositionGroup.W => Winger,
            _ => Striker
        };
    }

    /// <summary>The composites added to a group's default stats when they're asked for.</summary>
    public static IReadOnlyList<string> CompositesFor(PositionGroup group)
    {
        return group switch
        {
            PositionGroup.GK => [],
            PositionGroup.CB or PositionGroup.FB => [DefensiveActionsPer90, RelativeDefensiveActions],
            PositionGroup.DM or PositionGroup.CM => [DefensiveActionsPer90, RelativeDefensiveActions, EffortPer90],
            PositionGroup.AM => [GoalsMinusExpectedGoalsPer90, EffortPer90],
            _ => [GoalsMinusExpectedGoalsPer90, EffortPer90]
        };
    }

    /// <summary>Whether a key names a stat that isn't ranked because it's a season total or a usage number.</summary>
    public static bool IsTotal(string key)
    {
        return PlayerStatKeys.Resolve(key.Trim()) is { IsRate: false };
    }

    /// <summary>The metric a key names (a composite, or a stat with or without its group), or null when it names none.</summary>
    public static MetricSpec? Resolve(string key)
    {
        var name = key.Trim();

        if (PriceNames.FirstOrDefault(c => c.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } price)
        {
            return Price(price);
        }

        if (CompositeNames.FirstOrDefault(c => c.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } composite)
        {
            return Composite(composite);
        }

        // The usage numbers (minutes, appearances, distance) say how much he played, not how well; a season total
        // (saves, clean sheets, key headers) grows with the minutes, so it doesn't compare.
        if (PlayerStatKeys.Resolve(name) is not { IsRate: true } stat)
        {
            return null;
        }

        return new MetricSpec(
            Camel(stat.Name),
            Camel(stat.Group.ToString()!),
            stat.LowerIsBetter,
            (player, _) => stat.ValueOf(player.Detail));
    }

    private static MetricSpec Price(string name)
    {
        return new MetricSpec(name, PriceGroup, true, (player, _) => name switch
        {
            ValueMin => PlayerPrice.ParseRange(player.Contract?.Value)?.Min,
            ValueMax => PlayerPrice.ParseRange(player.Contract?.Value)?.Max,
            ValueMid => PlayerPrice.ParseRange(player.Contract?.Value) is { } range ? (range.Min + range.Max) / 2 : null,
            _ => player.Contract?.Wage?.Amount is { } wage ? (double)wage : null
        });
    }

    /// <summary>The season's average match rating as a metric, for a ratio's side (more is better); not a catalogue metric.</summary>
    public static MetricSpec Rating()
    {
        return new MetricSpec(
            "rating", RatingGroup, false,
            (player, _) => (player.AverageRating ?? player.Detail?.Usage.AverageRating) is > 0 and var rating ? rating : null);
    }

    public const string RatingGroup = "rating";

    /// <summary>
    /// A metric the CALLER defines as the ratio of two metrics (numerator / denominator x scale, none when either is missing or the denominator is 0),
    /// e.g. a performance index over a price: "er / valueMid". The direction follows the parts (a metric where more is better over a price where less is
    /// better is a "more is better" ratio); when the parts disagree it is "more is better" (use invert). No weights, no index: only the operation.
    /// </summary>
    public static MetricSpec Ratio(string name, MetricSpec numerator, MetricSpec denominator, double scale)
    {
        var agree = !numerator.LowerIsBetter == denominator.LowerIsBetter;

        return new MetricSpec(
            name, DerivedGroup, agree && numerator.LowerIsBetter,
            (player, pool) => numerator.Value(player, pool) is { } top && denominator.Value(player, pool) is { } bottom && bottom != 0
                && top / bottom * scale is var ratio && double.IsFinite(ratio) ? ratio : null,
            [numerator, denominator]);
    }

    // Per 90, from the game's own totals; each needs every stat it adds up, or the player has no number.
    private static MetricSpec Composite(string name)
    {
        return name switch
        {
            DefensiveActionsPer90 => new(name, CompositeGroup, false, (player, _) => DefensiveActions(player)),
            RelativeDefensiveActions => new(name, CompositeGroup, false, (player, pool) =>
                DefensiveActions(player) is { } actions && pool.TeamDefensiveActions.TryGetValue(player.TeamId, out var team) && team > 0
                    ? actions / team
                    : null),
            EffortPer90 => new(name, CompositeGroup, false, (player, _) => Sum(
                player, PlayerStatKeys.Pressing.PressuresAttemptedPer90, PlayerStatKeys.Defending.TacklesCompletedPer90,
                PlayerStatKeys.Defending.InterceptionsPer90, PlayerStatKeys.Physical.SprintsPer90)),
            CombinedAttackingActionsPer90 => new(name, CompositeGroup, false, (player, _) => CombinedAttackingActions(player)),
            CombinedDefensiveActionsPer90 => new(name, CompositeGroup, false, (player, _) => CombinedDefensiveActions(player)),
            ProgressionRate => new(name, CompositeGroup, false, (player, _) => Rate(player, Value(player, PlayerStatKeys.Passing.ProgressivePassesPer90))),
            KeyPassRate => new(name, CompositeGroup, false, (player, _) => Rate(player, Value(player, PlayerStatKeys.Creating.OpenPlayKeyPassesPer90))),
            CrossCompletedRate => new(name, CompositeGroup, false, (player, _) => Rate(player, Value(player, PlayerStatKeys.Creating.CrossesCompletedPer90))),
            ShotRate => new(name, CompositeGroup, false, (player, _) => Rate(player, Value(player, PlayerStatKeys.Shooting.ShotsPer90))),
            BoringPassRate => new(name, CompositeGroup, false, (player, _) => Rate(
                player,
                Value(player, PlayerStatKeys.Passing.PassesCompletedPer90) - Value(player, PlayerStatKeys.Passing.ProgressivePassesPer90)
                    - Value(player, PlayerStatKeys.Creating.OpenPlayKeyPassesPer90))),
            BadPassRate => new(name, CompositeGroup, true, (player, _) => Rate(
                player,
                Value(player, PlayerStatKeys.Passing.PassesAttemptedPer90) - Value(player, PlayerStatKeys.Passing.PassesCompletedPer90)
                    + Value(player, PlayerStatKeys.Creating.CrossAttemptsPer90) - Value(player, PlayerStatKeys.Creating.CrossesCompletedPer90))),
            AttackingActionShare => new(name, CompositeGroup, false, (player, pool) =>
                CombinedAttackingActions(player) is { } own
                && pool.TeamAttackingActionsPerGame.TryGetValue(player.TeamId, out var team) && team > 0
                    ? own / team
                    : null),
            DefensiveActionShare => new(name, CompositeGroup, false, (player, pool) =>
                CombinedDefensiveActions(player) is { } own
                && pool.TeamCombinedDefensiveActionsPerGame.TryGetValue(player.TeamId, out var team) && team > 0
                    ? own / team
                    : null),
            AllanEffortScore => new(name, CompositeGroup, false, (player, _) => AllanEffort(player)),
            NonPenaltyConversion => new(name, CompositeGroup, false, (player, _) => NonPenaltyConversionOf(player)),
            AerialDominanceIndex => new(name, CompositeGroup, false, (player, _) => AerialDominance(player)),
            TackleSuccessWithFouls => new(name, CompositeGroup, false, (player, _) => TackleSuccessWithFoulsOf(player)),
            _ => new(name, CompositeGroup, false, (player, _) => Value(player, PlayerStatKeys.Shooting.GoalsPer90) - Value(player, PlayerStatKeys.Shooting.ExpectedGoalsPer90))
        };
    }

    /// <summary>
    /// Goals without penalties / shots without penalties, as a fraction. The shots are the game's shots (a penalty counts as one of them: verified live,
    /// #163); none when he took no shot besides penalties.
    /// </summary>
    public static double? NonPenaltyConversionOf(PeerPlayer player)
    {
        if (player.Detail is not { } detail || Value(player, PlayerStatKeys.Shooting.GoalsPer90) is not { } goals
            || Value(player, PlayerStatKeys.Shooting.ShotsPer90) is not { } shots
            || Value(player, PlayerStatKeys.Shooting.PenaltiesTaken) is not { } taken
            || Value(player, PlayerStatKeys.Shooting.PenaltiesScored) is not { } scored)
        {
            return null;
        }

        // The totals are the rates back over the games, which leaves a residue of about 1e-16: rounded to the whole number
        // they are, so that shots which were all penalties leave none rather than 1e-16 of one.
        var games = detail.Usage.Minutes / 90.0;
        var total = Value(player, PlayerStatKeys.Shooting.ShotAttempts) ?? Math.Round(shots * games);
        var shotsWithoutPenalties = total - taken;

        return shotsWithoutPenalties > 0 ? Math.Max(0, Math.Round(goals * games) - scored) / shotsWithoutPenalties : null;
    }

    /// <summary>
    /// The Allan FCL spreadsheet's aerial dominance index (IDA, Zagueiros tab): the share of headers won as a fraction times the root
    /// of the headers won per 90. No weight in it: a definition, like the conversion above.
    /// </summary>
    public static double? AerialDominance(PeerPlayer player)
    {
        return Value(player, PlayerStatKeys.Aerial.HeaderCompletionPercentage) is { } percentage
               && Value(player, PlayerStatKeys.Aerial.HeadersCompletedPer90) is { } won
            ? percentage / 100 * Math.Sqrt(Math.Max(0, won))
            : null;
    }

    /// <summary>
    /// The sheet's "% Des": tackles won / (tackles attempted + fouls made), as a percentage; the fouls count as attempts, which the
    /// game's own tackleCompletionPercentage doesn't. None when he made neither.
    /// </summary>
    public static double? TackleSuccessWithFoulsOf(PeerPlayer player)
    {
        if (Value(player, PlayerStatKeys.Defending.TacklesCompletedPer90) is not { } won
            || Value(player, PlayerStatKeys.Defending.TacklesAttemptedPer90) is not { } attempted
            || Value(player, PlayerStatKeys.Defending.FoulsPer90) is not { } fouls)
        {
            return null;
        }

        return attempted + fouls > 0 ? won / (attempted + fouls) * 100 : null;
    }

    /// <summary>
    /// A metric the CALLER defines: the weighted sum of catalogue metrics of the request (weights may be negative), so an index like
    /// the sheets' Flair or ICO is data of the request, not code of the server. A player needs every part, or he has no value.
    /// More is better unless the caller inverts it.
    /// </summary>
    public static MetricSpec Derived(string name, IReadOnlyList<(MetricSpec Metric, double Weight)> parts)
    {
        return new MetricSpec(
            name, DerivedGroup, false,
            (player, pool) =>
            {
                double total = 0;

                foreach (var (metric, weight) in parts)
                {
                    if (metric.Value(player, pool) is not { } value)
                    {
                        return null;
                    }

                    total += weight * value;
                }

                return total;
            },
            parts.Select(p => p.Metric).ToList());
    }

    /// <summary>Passes attempted + crosses attempted + shots, per 90 (Mustermann's combined attacking actions).</summary>
    public static double? CombinedAttackingActions(PeerPlayer player)
    {
        return Sum(
            player, PlayerStatKeys.Passing.PassesAttemptedPer90, PlayerStatKeys.Creating.CrossAttemptsPer90, PlayerStatKeys.Shooting.ShotsPer90);
    }

    /// <summary>Tackles attempted + blocks + clearances + interceptions, per 90 (Mustermann's combined defensive actions).</summary>
    public static double? CombinedDefensiveActions(PeerPlayer player)
    {
        return Sum(
            player, PlayerStatKeys.Defending.TacklesAttemptedPer90, PlayerStatKeys.Defending.BlocksPer90,
            PlayerStatKeys.Defending.ClearancesPer90, PlayerStatKeys.Defending.InterceptionsPer90);
    }

    // A part of the combined attacking actions: a fraction (0.25 = a quarter of them), none without them.
    private static double? Rate(PeerPlayer player, double? part)
    {
        return part is { } value && CombinedAttackingActions(player) is > 0 and var actions ? value / actions : null;
    }

    /// <summary>
    /// The Allan FCL spreadsheet's effort score (Box-To-Box, "Placar de Esforco"), a heuristic and not a rate: distance run / 100 x 10,
    /// pressures attempted / 100 x 10, pressures completed / 50 x 10, tackles won x 10 and key tackles / 0.1 x 10 are on SEASON TOTALS
    /// (so they grow with the minutes and a 900-minute cut-off matters; the tackle terms dominate), while (distance per 90) / 12 x 10
    /// is a rate, minus 10 per goal-costing mistake (also a total). Checked against a cached row of the sheet (1335.48).
    /// </summary>
    public static double? AllanEffort(PeerPlayer player)
    {
        if (player.Detail is not { } detail || detail.Usage.DistanceKmPer90 is not { } distancePer90
            || Value(player, PlayerStatKeys.Pressing.PressuresAttemptedPer90) is not { } pressuresAttempted
            || Value(player, PlayerStatKeys.Pressing.PressuresCompletedPer90) is not { } pressuresCompleted
            || Value(player, PlayerStatKeys.Defending.TacklesCompletedPer90) is not { } tackles
            || Value(player, PlayerStatKeys.Defending.KeyTacklesPer90) is not { } keyTackles
            || Value(player, PlayerStatKeys.Defending.GoalMistakes) is not { } mistakes)
        {
            return null;
        }

        // The per-90 figures are the season's totals over the minutes, so a total is the rate back over 90 minutes.
        var games = detail.Usage.Minutes / 90.0;

        return (distancePer90 * games / 100 * 10)
            + (distancePer90 / 12 * 10)
            + (pressuresAttempted * games / 100 * 10)
            + (pressuresCompleted * games / 50 * 10)
            + (tackles * games * 10)
            + (keyTackles * games / 0.1 * 10)
            - (mistakes * 10);
    }

    /// <summary>Tackles won + interceptions + blocks + clearances per 90.</summary>
    public static double? DefensiveActions(PeerPlayer player)
    {
        return Sum(
            player, PlayerStatKeys.Defending.TacklesCompletedPer90, PlayerStatKeys.Defending.InterceptionsPer90,
            PlayerStatKeys.Defending.BlocksPer90, PlayerStatKeys.Defending.ClearancesPer90);
    }

    private static double? Sum(PeerPlayer player, params string[] names)
    {
        double total = 0;

        foreach (var name in names)
        {
            if (Value(player, name) is not { } value)
            {
                return null;
            }

            total += value;
        }

        return total;
    }

    private static double? Value(PeerPlayer player, string name)
    {
        return PlayerStatKeys.Resolve(name)?.ValueOf(player.Detail);
    }

    private static string Camel(string name)
    {
        return char.ToLowerInvariant(name[0]) + name[1..];
    }
}
