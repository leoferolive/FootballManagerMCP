namespace FootballManager.Domain.Players;

/// <summary>
/// The stats a player's season can be read in, by group, under the names the game's answer gives them (PascalCase;
/// the API writes them camelCase). A key names one of them: "pressing.pressuresAttemptedPer90", or just
/// "pressuresAttemptedPer90" (the names are unique across groups), or one of the usage numbers
/// ("usage.minutes", "usage.appearances", "usage.distanceKmPer90", or flat "minutes", "appearances", "distanceKmPer90").
/// </summary>
public static class PlayerStatKeys
{
    public const string Minutes = "Minutes";
    public const string Appearances = "Appearances";
    public const string DistanceKmPer90 = "DistanceKmPer90";
    private const string UsagePrefix = "usage";

    public static IReadOnlyList<string> UsageNames { get; } = [Minutes, Appearances, DistanceKmPer90];

    /// <summary>Group to its stats; the infrastructure's catalogue is checked against this in the tests.</summary>
    public static IReadOnlyDictionary<PlayerStatGroup, IReadOnlyList<string>> Names { get; } = new Dictionary<PlayerStatGroup, IReadOnlyList<string>>
    {
        [PlayerStatGroup.Shooting] =
        [
            "GoalsPer90", "ExpectedGoalsPer90", "NonPenaltyExpectedGoalsPer90", "ShotsPer90", "ShotsOnTargetPer90",
            "ShotsOutsideBoxPer90", "NonPenaltyExpectedGoalsPlusExpectedAssistsPer90"
        ],
        [PlayerStatGroup.Creating] =
        [
            "AssistsPer90", "ExpectedAssistsPer90", "OpenPlayKeyPassesPer90", "ChancesCreatedPer90", "DribblesMadePer90",
            "CrossAttemptsPer90", "CrossesCompletedPer90", "OpenPlayCrossCompletionPercentage", "FoulsAgainstPer90"
        ],
        [PlayerStatGroup.Passing] = ["ProgressivePassesPer90"],
        [PlayerStatGroup.Defending] =
        [
            "TacklesCompletedPer90", "TackleCompletionPercentage", "KeyTacklesPer90", "InterceptionsPer90", "BlocksPer90",
            "ShotsBlockedDefendingPer90", "ClearancesPer90", "PossessionWonPer90", "PossessionLostPer90", "GoalMistakes", "GoalMistakesPer90",
            "FoulsPer90"
        ],
        [PlayerStatGroup.Pressing] = ["PressuresAttemptedPer90", "PressuresCompletedPer90", "PressureSuccessPercentage"],
        [PlayerStatGroup.Aerial] = ["HeaderAttemptsPer90", "HeadersCompletedPer90", "HeaderCompletionPercentage", "KeyHeaders"],
        [PlayerStatGroup.Physical] = ["DistanceRanPer90", "SprintsPer90"],
        [PlayerStatGroup.Goalkeeping] =
        [
            "Saves", "SavesPer90", "SavesHeld", "SavesParried", "SavesTipped", "SavePercentage", "ExpectedSavePercentage",
            "ExpectedGoalsPrevented", "ExpectedGoalsPreventedPer90", "CleanSheets", "ConcededPer90"
        ]
    };

    /// <summary>Every key that can be named, as the API writes it, for an answer that lists them.</summary>
    public static IEnumerable<string> AllKeys()
    {
        return UsageNames.Select(name => $"{UsagePrefix}.{CamelCase(name)}")
            .Concat(Names.SelectMany(group => group.Value.Select(name => $"{CamelCase(group.Key.ToString())}.{CamelCase(name)}")));
    }

    /// <summary>The stat a key names, or null when it names none.</summary>
    public static PlayerStatKey? Resolve(string? key)
    {
        var text = key ?? string.Empty;
        var dot = text.IndexOf('.', StringComparison.Ordinal);
        var prefix = dot < 0 ? null : text[..dot].Trim();
        var name = (dot < 0 ? text : text[(dot + 1)..]).Trim();

        if (prefix is null || prefix.Equals(UsagePrefix, StringComparison.OrdinalIgnoreCase))
        {
            if (UsageNames.FirstOrDefault(n => n.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } usage)
            {
                return new PlayerStatKey(null, usage);
            }
        }

        foreach (var (group, names) in Names)
        {
            if ((prefix is null || prefix.Equals(group.ToString(), StringComparison.OrdinalIgnoreCase))
                && names.FirstOrDefault(n => n.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } stat)
            {
                return new PlayerStatKey(group, stat);
            }
        }

        return null;
    }

    private static string CamelCase(string name)
    {
        return char.ToLowerInvariant(name[0]) + name[1..];
    }
}

/// <summary>One stat of a player's season: in a group, or (without one) a usage number.</summary>
public sealed record PlayerStatKey(PlayerStatGroup? Group, string Name)
{
    /// <summary>
    /// Whether the stat is a rate (per 90) or a percentage of a group, which a handful of minutes can blow up; totals
    /// (saves, clean sheets, goal mistakes, ...) and the usage numbers are not.
    /// </summary>
    public bool IsRate => Group is not null
                          && (Name.EndsWith("Per90", StringComparison.Ordinal) || Name.EndsWith("Percentage", StringComparison.Ordinal));

    /// <summary>The player's value for it, or null when he has none (a group the game didn't track, too few minutes).</summary>
    public double? ValueOf(PlayerSeasonDetail? detail)
    {
        if (detail is null)
        {
            return null;
        }

        if (Group is not { } group)
        {
            return Name switch
            {
                PlayerStatKeys.Minutes => detail.Usage.Minutes,
                PlayerStatKeys.Appearances => detail.Usage.Appearances,
                _ => detail.Usage.DistanceKmPer90
            };
        }

        return detail.Groups.TryGetValue(group, out var stats) && stats.TryGetValue(Name, out var value) ? value : null;
    }
}
