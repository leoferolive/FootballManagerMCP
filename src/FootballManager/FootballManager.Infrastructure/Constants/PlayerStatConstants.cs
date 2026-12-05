using FootballManager.Domain.Players;

namespace FootballManager.Infrastructure.Constants;

// The player properties behind each stat group, read the same way for the user's squad and for any other team's. Each
// is a record holding the value and how many matches it covers, which the game keeps for the season, all competitive
// matches for the club together. A "Per90" property is already per 90 minutes played; a "Percentage" runs 0-100.
//
// Names the stats screens use that the player never answers in FM27 27.1.1 (pending, even in the user's own squad):
// TacklesWonPer90 (TacklesCompletedPer90 is the same count), ClearCutChances, SavesPercentage (the player's is
// TotalSavePercentage), PlayerOfTheMatchAwards, FinalThirdPasses, FoulsPer90 (FoulsMade and FoulsAgainst are totals
// it answers, divided by the minutes). TotalSavesPer90 is left out too: the game rounds it to a whole number (36 saves
// in 15 matches reads 2), so saves are read as a total and divided by the minutes instead.
internal static class PlayerStatConstants
{
    // Saves in total; the per-90 rate is worked out from it and the minutes.
    public const string TotalSaves = "TotalSaves";

    // What the game calls the save percentage it would expect from the shots faced (0-100); read as ExpectedSavePercentage.
    public const string TotalExpectedSavePercentage = "TotalExpectedSavePercentage";

    // The share of the shots on target he faced that he saved (0-100); read as SavePercentage.
    public const string TotalSavePercentage = "TotalSavePercentage";

    // Fouls committed and won in total; the per-90 rates are worked out from them and the minutes.
    public const string FoulsMade = "FoulsMade";
    public const string FoulsAgainst = "FoulsAgainst";

    // Worked out from the totals the game keeps, never from per-90 figures it has already rounded.
    public const string ExpectedAssistsPer90 = "ExpectedAssistsPer90";
    public const string NonPenaltyExpectedGoalsPer90 = "NonPenaltyExpectedGoalsPer90";
    public const string NonPenaltyExpectedGoalsPlusExpectedAssistsPer90 = "NonPenaltyExpectedGoalsPlusExpectedAssistsPer90";
    public const string PressureSuccessPercentage = "PressureSuccessPercentage";
    public const string SavesPer90 = "SavesPer90";
    public const string FoulsPer90 = "FoulsPer90";
    public const string FoulsAgainstPer90 = "FoulsAgainstPer90";

    /// <summary>The game's property paths of each group's stats; the stat's name in the answer is the path, but for the renamed ones.</summary>
    public static readonly IReadOnlyDictionary<PlayerStatGroup, string[]> Groups = new Dictionary<PlayerStatGroup, string[]>
    {
        [PlayerStatGroup.Shooting] = ["GoalsPer90", "ExpectedGoalsPer90", GameConstants.ShotsPer90, "ShotsOnTargetPer90", "ShotsOutsideBoxPer90"],
        [PlayerStatGroup.Creating] =
        [
            "AssistsPer90", "OpenPlayKeyPassesPer90", "ChancesCreatedPer90", "DribblesMadePer90", "CrossAttemptsPer90",
            "CrossesCompletedPer90", "OpenPlayCrossCompletionPercentage"
        ],
        [PlayerStatGroup.Passing] = ["ProgressivePassesPer90"],
        [PlayerStatGroup.Defending] =
        [
            "TacklesCompletedPer90", "TackleCompletionPercentage", "KeyTacklesPer90", "InterceptionsPer90", "BlocksPer90",
            "ShotsBlockedDefendingPer90", "ClearancesPer90", "PossessionWonPer90", "PossessionLostPer90", "GoalMistakes"
        ],
        [PlayerStatGroup.Pressing] = ["PressuresAttemptedPer90", "PressuresCompletedPer90"],
        [PlayerStatGroup.Aerial] = ["HeaderAttemptsPer90", "HeadersCompletedPer90", "HeaderCompletionPercentage", "KeyHeaders"],
        [PlayerStatGroup.Physical] = ["DistanceRanPer90", "SprintsPer90"],
        [PlayerStatGroup.Goalkeeping] =
        [
            TotalSaves, "SavesHeld", "SavesParried", "SavesTipped", TotalSavePercentage, TotalExpectedSavePercentage, "ExpectedGoalsPrevented",
            "ExpectedGoalsPreventedPer90", "CleanSheets", "ConcededPer90"
        ]
    };

    // What the rates worked out per 90 need besides each group's own stats.
    private static readonly IReadOnlyDictionary<PlayerStatGroup, string[]> Inputs = new Dictionary<PlayerStatGroup, string[]>
    {
        [PlayerStatGroup.Shooting] = [GameConstants.NonPenaltyExpectedGoals, GameConstants.ExpectedAssists],
        [PlayerStatGroup.Creating] = [GameConstants.ExpectedAssists, FoulsAgainst],
        [PlayerStatGroup.Defending] = [FoulsMade]
    };

    /// <summary>The paths to read for these groups: their stats, the minutes and appearances, and what the worked-out rates need.</summary>
    public static IEnumerable<string> PathsFor(IReadOnlyCollection<PlayerStatGroup> groups)
    {
        var wanted = groups.Where(group => Groups.ContainsKey(group)).Distinct().ToList();

        if (wanted.Count == 0)
        {
            return [];
        }

        return wanted
            .SelectMany(group => Groups[group].Concat(Inputs.GetValueOrDefault(group, [])))
            .Concat([GameConstants.Appearances, GameConstants.Minutes])
            .Distinct();
    }
}
