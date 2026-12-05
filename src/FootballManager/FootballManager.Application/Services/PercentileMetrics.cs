using FootballManager.Domain.Players;

namespace FootballManager.Application.Services;

/// <summary>One thing a player is ranked in: a stat of the game's, or a composite worked out from several.</summary>
internal sealed record MetricSpec(string Key, string Group, bool LowerIsBetter, Func<PeerPlayer, PeerPool, double?> Value);

/// <summary>
/// What can be ranked: the stats of <see cref="PlayerStatKeys"/> (not the usage numbers) and a handful of composites with
/// fixed formulas, the sets each position group is ranked in by default, and the stats where less is better.
/// </summary>
internal static class PercentileMetrics
{
    public const string CompositeGroup = "composite";
    public const string DefensiveActionsPer90 = "defensiveActionsPer90";
    public const string RelativeDefensiveActions = "relativeDefensiveActions";
    public const string EffortPer90 = "effortPer90";
    public const string GoalsMinusExpectedGoalsPer90 = "goalsMinusExpectedGoalsPer90";

    /// <summary>The stats where a lower number is the better one: they're flipped so a high percentile is always good.</summary>
    public static readonly IReadOnlySet<string> LowerIsBetter = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "PossessionLostPer90", "FoulsPer90", "GoalMistakesPer90", "ConcededPer90"
    };

    public static IReadOnlyList<string> CompositeNames { get; } =
        [DefensiveActionsPer90, RelativeDefensiveActions, EffortPer90, GoalsMinusExpectedGoalsPer90];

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
            LowerIsBetter.Contains(stat.Name),
            (player, _) => stat.ValueOf(player.Detail));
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
                player, "PressuresAttemptedPer90", "TacklesCompletedPer90", "InterceptionsPer90", "SprintsPer90")),
            _ => new(name, CompositeGroup, false, (player, _) => Value(player, "GoalsPer90") - Value(player, "ExpectedGoalsPer90"))
        };
    }

    /// <summary>Tackles won + interceptions + blocks + clearances per 90.</summary>
    public static double? DefensiveActions(PeerPlayer player)
    {
        return Sum(player, "TacklesCompletedPer90", "InterceptionsPer90", "BlocksPer90", "ClearancesPer90");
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
