using FootballManager.Domain.Players;

namespace FootballManager.Infrastructure.Constants;

// The player properties behind each stat group, read the same way for the user's squad and for any other team's. Each
// answers the season, all competitive matches for the club together, as a value or a record of the value and how many
// matches it covers.
//
// The game's "Per90" properties are exactly total ÷ minutes × 90, but it answers 0 for them below 72 season minutes
// (and for distance below 90), and rounds or truncates some (TotalSavesPer90 is truncated to a whole number: 36 saves in
// 15 matches reads 2). So every rate whose total the player has is worked out from the total; only four are
// read as they come: ShotsPer90, ShotsOutsideBoxPer90 and SprintsPer90, which have no total, and ClearancesPer90,
// whose total is 0 for a goalkeeper (Clearances 0, ClearancesPer90 0.52) though the game counts his clearances. A
// "Percentage" runs 0-100.
//
// Names the stats screens use that the player never answers in FM27 27.1.1 (pending, even in the user's own squad):
// TacklesWonPer90 (TackleCompleted is the same count), ClearCutChances, SavesPercentage (the player's is
// TotalSavePercentage), PlayerOfTheMatchAwards, FinalThirdPasses, FoulsPer90 (FoulsMade is its total).
internal static class PlayerStatConstants
{
    public const string DistanceRan = "DistanceRan";
    public const string PossessionLost = "PossessionLost";
    public const string TotalSaves = "TotalSaves";
    public const string Conceded = "Conceded";
    public const string CleanSheets = "CleanSheets";
    public const string PressuresAttempted = "PressuresAttempted";
    public const string PressuresCompleted = "PressuresCompleted";

    // Worked out from two totals, so they're not in the per-group lists.
    public const string NonPenaltyExpectedGoalsPlusExpectedAssistsPer90 = "NonPenaltyExpectedGoalsPlusExpectedAssistsPer90";
    public const string PressureSuccessPercentage = "PressureSuccessPercentage";

    /// <summary>
    /// The groups whose numbers come from the game's possession and running tracking, which it doesn't do for every
    /// match (the lower leagues, amateur sides): without it their zeroes mean "not recorded", so they're left out.
    /// </summary>
    public static readonly IReadOnlySet<PlayerStatGroup> TrackingDependent = new HashSet<PlayerStatGroup>
    {
        PlayerStatGroup.Pressing, PlayerStatGroup.Passing, PlayerStatGroup.Physical, PlayerStatGroup.Defending
    };

    public static readonly IReadOnlyDictionary<PlayerStatGroup, PlayerStat[]> Groups = new Dictionary<PlayerStatGroup, PlayerStat[]>
    {
        [PlayerStatGroup.Shooting] =
        [
            new("GoalsPer90", "Goals", PerNinety: true),
            new("ExpectedGoalsPer90", "ExpectedGoals", PerNinety: true),
            new("NonPenaltyExpectedGoalsPer90", "NonPenaltyExpectedGoals", PerNinety: true),
            new("ShotsPer90", GameConstants.ShotsPer90),
            new("ShotsOnTargetPer90", "ShotsOnTarget", PerNinety: true),
            new("ShotsOutsideBoxPer90", "ShotsOutsideBoxPer90")
        ],
        [PlayerStatGroup.Creating] =
        [
            new("AssistsPer90", "Assists", PerNinety: true),
            new("ExpectedAssistsPer90", "ExpectedAssists", PerNinety: true),
            new("OpenPlayKeyPassesPer90", "OpenPlayKeyPasses", PerNinety: true),
            new("ChancesCreatedPer90", "ChancesCreated", PerNinety: true),
            new("DribblesMadePer90", "DribblesMade", PerNinety: true),
            new("CrossAttemptsPer90", "CrossAttempts", PerNinety: true),
            new("CrossesCompletedPer90", "CrossesCompleted", PerNinety: true),
            new("OpenPlayCrossCompletionPercentage", "OpenPlayCrossCompletionPercentage"),
            new("FoulsAgainstPer90", "FoulsAgainst", PerNinety: true)
        ],
        [PlayerStatGroup.Passing] = [new("ProgressivePassesPer90", "ProgressivePasses", PerNinety: true)],
        [PlayerStatGroup.Defending] =
        [
            new("TacklesCompletedPer90", "TackleCompleted", PerNinety: true),
            new("TackleCompletionPercentage", "TackleCompletionPercentage"),
            new("KeyTacklesPer90", "KeyTackles", PerNinety: true),
            new("InterceptionsPer90", "Interceptions", PerNinety: true),
            new("BlocksPer90", "Blocks", PerNinety: true),
            new("ShotsBlockedDefendingPer90", "ShotsBlockedDefending", PerNinety: true),
            new("ClearancesPer90", "ClearancesPer90"),
            new("PossessionWonPer90", "PossessionWon", PerNinety: true),
            new("PossessionLostPer90", PossessionLost, PerNinety: true),
            new("GoalMistakes", "GoalMistakes"),
            new("GoalMistakesPer90", "GoalMistakes", PerNinety: true),
            new("FoulsPer90", "FoulsMade", PerNinety: true)
        ],
        [PlayerStatGroup.Pressing] =
        [
            new("PressuresAttemptedPer90", PressuresAttempted, PerNinety: true),
            new("PressuresCompletedPer90", PressuresCompleted, PerNinety: true)
        ],
        [PlayerStatGroup.Aerial] =
        [
            new("HeaderAttemptsPer90", "HeaderAttempts", PerNinety: true),
            new("HeadersCompletedPer90", "HeaderCompleted", PerNinety: true),
            new("HeaderCompletionPercentage", "HeaderCompletionPercentage"),
            new("KeyHeaders", "KeyHeaders")
        ],
        [PlayerStatGroup.Physical] =
        [
            new("DistanceRanPer90", DistanceRan, PerNinety: true),
            new("SprintsPer90", "SprintsPer90")
        ],
        [PlayerStatGroup.Goalkeeping] =
        [
            new("Saves", TotalSaves),
            new("SavesPer90", TotalSaves, PerNinety: true),
            new("SavesHeld", "SavesHeld"),
            new("SavesParried", "SavesParried"),
            new("SavesTipped", "SavesTipped"),
            new("SavePercentage", "TotalSavePercentage"),
            new("ExpectedSavePercentage", "TotalExpectedSavePercentage"),
            new("ExpectedGoalsPrevented", "ExpectedGoalsPrevented"),
            new("ExpectedGoalsPreventedPer90", "ExpectedGoalsPrevented", PerNinety: true),
            new("CleanSheets", CleanSheets),
            new("ConcededPer90", Conceded, PerNinety: true)
        ]
    };

    /// <summary>
    /// The paths to read for these groups: their stats, the minutes and appearances, what the tracking check and
    /// and the two-total rates need.
    /// </summary>
    public static IEnumerable<string> PathsFor(IReadOnlyCollection<PlayerStatGroup> groups, bool withUsage = false)
    {
        var wanted = groups.Where(Groups.ContainsKey).Distinct().ToList();

        // With no group, the usage alone (what a minutes cut-off reads) still needs the minutes and the tracking check.
        if (wanted.Count == 0 && !withUsage)
        {
            return [];
        }

        return wanted
            .SelectMany(group => Groups[group].Select(stat => stat.Path))
            .Concat([GameConstants.Appearances, GameConstants.Minutes, DistanceRan, PossessionLost])
            .Concat(wanted.Contains(PlayerStatGroup.Shooting) ? [GameConstants.NonPenaltyExpectedGoals, GameConstants.ExpectedAssists] : [])
            .Distinct();
    }
}
