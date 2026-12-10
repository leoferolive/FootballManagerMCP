namespace FootballManager.Domain.Players;

/// <summary>
/// The stats a player's season can be read in, by group, under the names the game's answer gives them (PascalCase;
/// the API writes them camelCase). A key names one of them: "pressing.pressuresAttemptedPer90", or just
/// "pressuresAttemptedPer90" (the names are unique across groups), or one of the usage numbers
/// ("usage.minutes", "usage.appearances", "usage.distanceKmPer90", "usage.startingAppearances", "usage.subAppearances",
/// "usage.playerOfTheMatchAwards", "usage.averageRating", "usage.heightCm", or flat "minutes", "appearances", ...).
/// </summary>
public static class PlayerStatKeys
{
    public const string Minutes = "Minutes";
    public const string Appearances = "Appearances";
    public const string DistanceKmPer90 = "DistanceKmPer90";
    public const string StartingAppearances = "StartingAppearances";
    public const string SubAppearances = "SubAppearances";
    public const string PlayerOfTheMatchAwards = "PlayerOfTheMatchAwards";
    public const string AverageRating = "AverageRating";
    public const string HeightCm = "HeightCm";
    private const string UsagePrefix = "usage";

    public static IReadOnlyList<string> UsageNames { get; } =
        [Minutes, Appearances, DistanceKmPer90, StartingAppearances, SubAppearances, PlayerOfTheMatchAwards, AverageRating, HeightCm];

    /// <summary>The stats of each group, named once here: the infrastructure maps them to the game's paths with these constants.</summary>
    public static class Shooting
    {
        public const string GoalsPer90 = "GoalsPer90";
        public const string ExpectedGoalsPer90 = "ExpectedGoalsPer90";
        public const string NonPenaltyExpectedGoalsPer90 = "NonPenaltyExpectedGoalsPer90";
        public const string ShotsPer90 = "ShotsPer90";
        public const string ShotsOnTargetPer90 = "ShotsOnTargetPer90";
        public const string ShotsOutsideBoxPer90 = "ShotsOutsideBoxPer90";
        public const string NonPenaltyExpectedGoalsPlusExpectedAssistsPer90 = "NonPenaltyExpectedGoalsPlusExpectedAssistsPer90";
        public const string ShotsOnTargetPercentage = "ShotsOnTargetPercentage";
        public const string ShotAttempts = "ShotAttempts";
        public const string PenaltiesTaken = "PenaltiesTaken";
        public const string PenaltiesScored = "PenaltiesScored";
        public const string GoalsOutsideBox = "GoalsOutsideBox";
        public const string GoalsOutsideBoxPer90 = "GoalsOutsideBoxPer90";
        public const string PenaltiesTakenPer90 = "PenaltiesTakenPer90";
        public const string PenaltiesScoredPer90 = "PenaltiesScoredPer90";
        public const string GoalsFromDirectFreeKicks = "GoalsFromDirectFreeKicks";
        public const string FreeKickShots = "FreeKickShots";
    }

    public static class Creating
    {
        public const string AssistsPer90 = "AssistsPer90";
        public const string ExpectedAssistsPer90 = "ExpectedAssistsPer90";
        public const string KeyPassesPer90 = "KeyPassesPer90";
        public const string OpenPlayKeyPassesPer90 = "OpenPlayKeyPassesPer90";
        public const string ChancesCreatedPer90 = "ChancesCreatedPer90";
        public const string DribblesMadePer90 = "DribblesMadePer90";
        public const string CrossAttemptsPer90 = "CrossAttemptsPer90";
        public const string CrossesCompletedPer90 = "CrossesCompletedPer90";
        public const string OpenPlayCrossCompletionPercentage = "OpenPlayCrossCompletionPercentage";
        public const string FoulsAgainstPer90 = "FoulsAgainstPer90";
        public const string OpenPlayCrossesAttempted = "OpenPlayCrossesAttempted";
        public const string OpenPlayCrossesAttemptedPer90 = "OpenPlayCrossesAttemptedPer90";
        public const string OpenPlayCrossesCompleted = "OpenPlayCrossesCompleted";
        public const string OpenPlayCrossesCompletedPer90 = "OpenPlayCrossesCompletedPer90";
    }

    public static class Passing
    {
        public const string ProgressivePassesPer90 = "ProgressivePassesPer90";
        public const string PassesAttempted = "PassesAttempted";
        public const string PassesAttemptedPer90 = "PassesAttemptedPer90";
        public const string PassesCompleted = "PassesCompleted";
        public const string PassesCompletedPer90 = "PassesCompletedPer90";
        public const string PassCompletionPercentage = "PassCompletionPercentage";
    }

    public static class Defending
    {
        public const string TacklesCompletedPer90 = "TacklesCompletedPer90";
        public const string TacklesAttemptedPer90 = "TacklesAttemptedPer90";
        public const string TackleCompletionPercentage = "TackleCompletionPercentage";
        public const string KeyTacklesPer90 = "KeyTacklesPer90";
        public const string InterceptionsPer90 = "InterceptionsPer90";
        public const string BlocksPer90 = "BlocksPer90";
        public const string ShotsBlockedDefendingPer90 = "ShotsBlockedDefendingPer90";
        public const string ClearancesPer90 = "ClearancesPer90";
        public const string PossessionWonPer90 = "PossessionWonPer90";
        public const string PossessionLostPer90 = "PossessionLostPer90";
        public const string GoalMistakes = "GoalMistakes";
        public const string GoalMistakesPer90 = "GoalMistakesPer90";
        public const string FoulsPer90 = "FoulsPer90";
    }

    public static class Pressing
    {
        public const string PressuresAttemptedPer90 = "PressuresAttemptedPer90";
        public const string PressuresCompletedPer90 = "PressuresCompletedPer90";
        public const string PressureSuccessPercentage = "PressureSuccessPercentage";
    }

    public static class Aerial
    {
        public const string HeaderAttemptsPer90 = "HeaderAttemptsPer90";
        public const string HeadersCompletedPer90 = "HeadersCompletedPer90";
        public const string HeaderCompletionPercentage = "HeaderCompletionPercentage";
        public const string KeyHeaders = "KeyHeaders";
        public const string KeyHeadersPer90 = "KeyHeadersPer90";
    }

    public static class Physical
    {
        public const string DistanceRanPer90 = "DistanceRanPer90";
        public const string SprintsPer90 = "SprintsPer90";
    }

    public static class Goalkeeping
    {
        public const string Saves = "Saves";
        public const string SavesPer90 = "SavesPer90";
        public const string SavesHeld = "SavesHeld";
        public const string SavesHeldPer90 = "SavesHeldPer90";
        public const string SavesParried = "SavesParried";
        public const string SavesParriedPer90 = "SavesParriedPer90";
        public const string SavesTipped = "SavesTipped";
        public const string SavesTippedPer90 = "SavesTippedPer90";
        public const string SavePercentage = "SavePercentage";
        public const string ExpectedSavePercentage = "ExpectedSavePercentage";
        public const string ExpectedGoalsPrevented = "ExpectedGoalsPrevented";
        public const string ExpectedGoalsPreventedPer90 = "ExpectedGoalsPreventedPer90";
        public const string CleanSheets = "CleanSheets";
        public const string ConcededPer90 = "ConcededPer90";
        public const string PenaltiesFaced = "PenaltiesFaced";
        public const string PenaltiesSaved = "PenaltiesSaved";
    }

    public static class Discipline
    {
        public const string YellowCards = "YellowCards";
        public const string YellowCardsPer90 = "YellowCardsPer90";
        public const string RedCards = "RedCards";
        public const string RedCardsPer90 = "RedCardsPer90";
        public const string Offsides = "Offsides";
        public const string OffsidesPer90 = "OffsidesPer90";
    }

    /// <summary>The stats where a lower number is the better one: percentiles flip them so a high one is always good.</summary>
    public static IReadOnlySet<string> LowerIsBetter { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        Defending.PossessionLostPer90, Defending.FoulsPer90, Defending.GoalMistakesPer90, Goalkeeping.ConcededPer90,
        Discipline.YellowCardsPer90, Discipline.RedCardsPer90, Discipline.OffsidesPer90
    };

    /// <summary>Group to its stats; the infrastructure's catalogue is checked against this in the tests (Every_stat_name_of_the_domain_is_mapped_to_a_path_or_worked_out_from_totals).</summary>
    public static IReadOnlyDictionary<PlayerStatGroup, IReadOnlyList<string>> Names { get; } = new Dictionary<PlayerStatGroup, IReadOnlyList<string>>
    {
        [PlayerStatGroup.Shooting] =
        [
            Shooting.GoalsPer90, Shooting.ExpectedGoalsPer90, Shooting.NonPenaltyExpectedGoalsPer90, Shooting.ShotsPer90,
            Shooting.ShotsOnTargetPer90, Shooting.ShotsOutsideBoxPer90, Shooting.NonPenaltyExpectedGoalsPlusExpectedAssistsPer90,
            Shooting.ShotsOnTargetPercentage, Shooting.ShotAttempts, Shooting.PenaltiesTaken, Shooting.PenaltiesScored, Shooting.GoalsOutsideBox,
            Shooting.GoalsFromDirectFreeKicks, Shooting.FreeKickShots, Shooting.GoalsOutsideBoxPer90, Shooting.PenaltiesTakenPer90,
            Shooting.PenaltiesScoredPer90
        ],
        [PlayerStatGroup.Creating] =
        [
            Creating.AssistsPer90, Creating.ExpectedAssistsPer90, Creating.KeyPassesPer90, Creating.OpenPlayKeyPassesPer90, Creating.ChancesCreatedPer90,
            Creating.DribblesMadePer90, Creating.CrossAttemptsPer90, Creating.CrossesCompletedPer90,
            Creating.OpenPlayCrossCompletionPercentage, Creating.FoulsAgainstPer90, Creating.OpenPlayCrossesAttempted,
            Creating.OpenPlayCrossesAttemptedPer90, Creating.OpenPlayCrossesCompleted, Creating.OpenPlayCrossesCompletedPer90
        ],
        [PlayerStatGroup.Passing] =
        [
            Passing.ProgressivePassesPer90, Passing.PassesAttempted, Passing.PassesAttemptedPer90, Passing.PassesCompleted,
            Passing.PassesCompletedPer90, Passing.PassCompletionPercentage
        ],
        [PlayerStatGroup.Defending] =
        [
            Defending.TacklesCompletedPer90, Defending.TacklesAttemptedPer90, Defending.TackleCompletionPercentage, Defending.KeyTacklesPer90,
            Defending.InterceptionsPer90, Defending.BlocksPer90, Defending.ShotsBlockedDefendingPer90, Defending.ClearancesPer90,
            Defending.PossessionWonPer90, Defending.PossessionLostPer90, Defending.GoalMistakes, Defending.GoalMistakesPer90,
            Defending.FoulsPer90
        ],
        [PlayerStatGroup.Pressing] = [Pressing.PressuresAttemptedPer90, Pressing.PressuresCompletedPer90, Pressing.PressureSuccessPercentage],
        [PlayerStatGroup.Aerial] =
        [
            Aerial.HeaderAttemptsPer90, Aerial.HeadersCompletedPer90, Aerial.HeaderCompletionPercentage, Aerial.KeyHeaders, Aerial.KeyHeadersPer90
        ],
        [PlayerStatGroup.Physical] = [Physical.DistanceRanPer90, Physical.SprintsPer90],
        [PlayerStatGroup.Goalkeeping] =
        [
            Goalkeeping.Saves, Goalkeeping.SavesPer90, Goalkeeping.SavesHeld, Goalkeeping.SavesParried, Goalkeeping.SavesTipped,
            Goalkeeping.SavesHeldPer90, Goalkeeping.SavesParriedPer90, Goalkeeping.SavesTippedPer90,
            Goalkeeping.SavePercentage, Goalkeeping.ExpectedSavePercentage, Goalkeeping.ExpectedGoalsPrevented,
            Goalkeeping.ExpectedGoalsPreventedPer90, Goalkeeping.CleanSheets, Goalkeeping.ConcededPer90,
            Goalkeeping.PenaltiesFaced, Goalkeeping.PenaltiesSaved
        ],
        [PlayerStatGroup.Discipline] =
        [
            Discipline.YellowCards, Discipline.YellowCardsPer90, Discipline.RedCards, Discipline.RedCardsPer90,
            Discipline.Offsides, Discipline.OffsidesPer90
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

    /// <summary>Whether a lower number is the better one (possessions lost, fouls, mistakes, goals conceded).</summary>
    public bool LowerIsBetter => Group is not null && PlayerStatKeys.LowerIsBetter.Contains(Name);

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
                PlayerStatKeys.StartingAppearances => detail.Usage.StartingAppearances,
                PlayerStatKeys.SubAppearances => detail.Usage.SubAppearances,
                PlayerStatKeys.PlayerOfTheMatchAwards => detail.Usage.PlayerOfTheMatchAwards,
                PlayerStatKeys.AverageRating => detail.Usage.AverageRating,
                PlayerStatKeys.HeightCm => detail.Usage.HeightCm,
                _ => detail.Usage.DistanceKmPer90
            };
        }

        return detail.Groups.TryGetValue(group, out var stats) && stats.TryGetValue(Name, out var value) ? value : null;
    }
}
