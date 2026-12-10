using FootballManager.Domain.Players;

namespace FootballManager.Infrastructure.Constants;

// The stats are named in the Domain's PlayerStatKeys (once, for the answer, the sort and the percentiles); this maps each
// of those names to the player property it is read from.
//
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
// TacklesWonPer90 (TackleCompleted is the same count), ClearCutChances (ChancesCreated is the "Oportunidades Claras de Golo
// criadas" column: validated 65/65 against the game's own export), SavesPercentage (the player's is
// TotalSavePercentage), PlayerOfTheMatchAwards (ManOfMatch is the count), FinalThirdPasses, FoulsPer90 (FoulsMade is
// its total). Not in the game at all: goals scored from open-play crosses, key interceptions, shots on target from
// free kicks (FreeKickShots counts the shots, GoalsFromDfks the goals).
internal static class PlayerStatConstants
{
    public const string DistanceRan = "DistanceRan";
    public const string PossessionLost = "PossessionLost";
    public const string TotalSaves = "TotalSaves";
    public const string Conceded = "Conceded";
    public const string CleanSheets = "CleanSheets";
    public const string PressuresAttempted = "PressuresAttempted";
    public const string PressuresCompleted = "PressuresCompleted";
    public const string PassAttempts = "PassAttempts";
    public const string PassCompleted = "PassCompleted";

    // The usage numbers every stat read also asks for: the starts and the bench, the awards and the rating, the height.
    public const string StartingAppearances = "StartingAppearances";
    public const string SubAppearances = "SubAppearances";
    public const string ManOfMatch = "ManOfMatch";
    public const string OverallAverageRating = "OverallAverageRating";
    public const string Height = "Height";

    // Worked out from two totals, so they're not in the per-group lists. Their names are the Domain's, as every stat's is.
    public const string NonPenaltyExpectedGoalsPlusExpectedAssistsPer90 = PlayerStatKeys.Shooting.NonPenaltyExpectedGoalsPlusExpectedAssistsPer90;
    public const string PressureSuccessPercentage = PlayerStatKeys.Pressing.PressureSuccessPercentage;
    public const string PassCompletionPercentage = PlayerStatKeys.Passing.PassCompletionPercentage;
    public const string ShotsOnTargetPercentage = PlayerStatKeys.Shooting.ShotsOnTargetPercentage;
    public const string ShotAttempts = "ShotAttempts";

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
            new(PlayerStatKeys.Shooting.GoalsPer90, "Goals", PerNinety: true),
            new(PlayerStatKeys.Shooting.ExpectedGoalsPer90, "ExpectedGoals", PerNinety: true),
            new(PlayerStatKeys.Shooting.NonPenaltyExpectedGoalsPer90, "NonPenaltyExpectedGoals", PerNinety: true),
            new(PlayerStatKeys.Shooting.ShotsPer90, GameConstants.ShotsPer90),
            new(PlayerStatKeys.Shooting.ShotsOnTargetPer90, "ShotsOnTarget", PerNinety: true),
            new(PlayerStatKeys.Shooting.ShotsOutsideBoxPer90, "ShotsOutsideBoxPer90"),
            new(PlayerStatKeys.Shooting.PenaltiesTaken, "PenaltiesTaken"),
            new(PlayerStatKeys.Shooting.PenaltiesScored, "PenaltiesScored"),
            new(PlayerStatKeys.Shooting.GoalsOutsideBox, "GoalsOutsideBox"),
            new(PlayerStatKeys.Shooting.GoalsOutsideBoxPer90, "GoalsOutsideBox", PerNinety: true),
            new(PlayerStatKeys.Shooting.PenaltiesTakenPer90, "PenaltiesTaken", PerNinety: true),
            new(PlayerStatKeys.Shooting.PenaltiesScoredPer90, "PenaltiesScored", PerNinety: true),
            new(PlayerStatKeys.Shooting.GoalsFromDirectFreeKicks, "GoalsFromDfks"),
            new(PlayerStatKeys.Shooting.FreeKickShots, "FreeKickShots")
        ],
        [PlayerStatGroup.Creating] =
        [
            new(PlayerStatKeys.Creating.AssistsPer90, "Assists", PerNinety: true),
            new(PlayerStatKeys.Creating.ExpectedAssistsPer90, "ExpectedAssists", PerNinety: true),
            new(PlayerStatKeys.Creating.KeyPassesPer90, "KeyPasses", PerNinety: true),
            new(PlayerStatKeys.Creating.OpenPlayKeyPassesPer90, "OpenPlayKeyPasses", PerNinety: true),
            new(PlayerStatKeys.Creating.ChancesCreatedPer90, "ChancesCreated", PerNinety: true),
            new(PlayerStatKeys.Creating.DribblesMadePer90, "DribblesMade", PerNinety: true),
            new(PlayerStatKeys.Creating.CrossAttemptsPer90, "CrossAttempts", PerNinety: true),
            new(PlayerStatKeys.Creating.CrossesCompletedPer90, "CrossesCompleted", PerNinety: true),
            new(PlayerStatKeys.Creating.OpenPlayCrossCompletionPercentage, "OpenPlayCrossCompletionPercentage"),
            new(PlayerStatKeys.Creating.FoulsAgainstPer90, "FoulsAgainst", PerNinety: true),
            new(PlayerStatKeys.Creating.OpenPlayCrossesAttempted, "OpenPlayCrossesAttempted"),
            new(PlayerStatKeys.Creating.OpenPlayCrossesAttemptedPer90, "OpenPlayCrossesAttempted", PerNinety: true),
            new(PlayerStatKeys.Creating.OpenPlayCrossesCompleted, "OpenPlayCrossesCompleted"),
            new(PlayerStatKeys.Creating.OpenPlayCrossesCompletedPer90, "OpenPlayCrossesCompleted", PerNinety: true)
        ],
        [PlayerStatGroup.Passing] =
        [
            new(PlayerStatKeys.Passing.ProgressivePassesPer90, "ProgressivePasses", PerNinety: true),
            new(PlayerStatKeys.Passing.PassesAttempted, PassAttempts),
            new(PlayerStatKeys.Passing.PassesAttemptedPer90, PassAttempts, PerNinety: true),
            new(PlayerStatKeys.Passing.PassesCompleted, PassCompleted),
            new(PlayerStatKeys.Passing.PassesCompletedPer90, PassCompleted, PerNinety: true)
        ],
        [PlayerStatGroup.Defending] =
        [
            new(PlayerStatKeys.Defending.TacklesCompletedPer90, "TackleCompleted", PerNinety: true),
            new(PlayerStatKeys.Defending.TacklesAttemptedPer90, "TackleAttempts", PerNinety: true),
            new(PlayerStatKeys.Defending.TackleCompletionPercentage, "TackleCompletionPercentage"),
            new(PlayerStatKeys.Defending.KeyTacklesPer90, "KeyTackles", PerNinety: true),
            new(PlayerStatKeys.Defending.InterceptionsPer90, "Interceptions", PerNinety: true),
            new(PlayerStatKeys.Defending.BlocksPer90, "Blocks", PerNinety: true),
            new(PlayerStatKeys.Defending.ShotsBlockedDefendingPer90, "ShotsBlockedDefending", PerNinety: true),
            new(PlayerStatKeys.Defending.ClearancesPer90, "ClearancesPer90"),
            new(PlayerStatKeys.Defending.PossessionWonPer90, "PossessionWon", PerNinety: true),
            new(PlayerStatKeys.Defending.PossessionLostPer90, PossessionLost, PerNinety: true),
            new(PlayerStatKeys.Defending.GoalMistakes, "GoalMistakes"),
            new(PlayerStatKeys.Defending.GoalMistakesPer90, "GoalMistakes", PerNinety: true),
            new(PlayerStatKeys.Defending.FoulsPer90, "FoulsMade", PerNinety: true)
        ],
        [PlayerStatGroup.Pressing] =
        [
            new(PlayerStatKeys.Pressing.PressuresAttemptedPer90, PressuresAttempted, PerNinety: true),
            new(PlayerStatKeys.Pressing.PressuresCompletedPer90, PressuresCompleted, PerNinety: true)
        ],
        [PlayerStatGroup.Aerial] =
        [
            new(PlayerStatKeys.Aerial.HeaderAttemptsPer90, "HeaderAttempts", PerNinety: true),
            new(PlayerStatKeys.Aerial.HeadersCompletedPer90, "HeaderCompleted", PerNinety: true),
            new(PlayerStatKeys.Aerial.HeaderCompletionPercentage, "HeaderCompletionPercentage"),
            new(PlayerStatKeys.Aerial.KeyHeaders, "KeyHeaders"),
            new(PlayerStatKeys.Aerial.KeyHeadersPer90, "KeyHeaders", PerNinety: true)
        ],
        [PlayerStatGroup.Physical] =
        [
            new(PlayerStatKeys.Physical.DistanceRanPer90, DistanceRan, PerNinety: true),
            new(PlayerStatKeys.Physical.SprintsPer90, "SprintsPer90")
        ],
        [PlayerStatGroup.Goalkeeping] =
        [
            new(PlayerStatKeys.Goalkeeping.Saves, TotalSaves),
            new(PlayerStatKeys.Goalkeeping.SavesPer90, TotalSaves, PerNinety: true),
            new(PlayerStatKeys.Goalkeeping.SavesHeld, "SavesHeld"),
            new(PlayerStatKeys.Goalkeeping.SavesParried, "SavesParried"),
            new(PlayerStatKeys.Goalkeeping.SavesTipped, "SavesTipped"),
            new(PlayerStatKeys.Goalkeeping.SavesHeldPer90, "SavesHeld", PerNinety: true),
            new(PlayerStatKeys.Goalkeeping.SavesParriedPer90, "SavesParried", PerNinety: true),
            new(PlayerStatKeys.Goalkeeping.SavesTippedPer90, "SavesTipped", PerNinety: true),
            new(PlayerStatKeys.Goalkeeping.SavePercentage, "TotalSavePercentage"),
            new(PlayerStatKeys.Goalkeeping.ExpectedSavePercentage, "TotalExpectedSavePercentage"),
            new(PlayerStatKeys.Goalkeeping.ExpectedGoalsPrevented, "ExpectedGoalsPrevented"),
            new(PlayerStatKeys.Goalkeeping.ExpectedGoalsPreventedPer90, "ExpectedGoalsPrevented", PerNinety: true),
            new(PlayerStatKeys.Goalkeeping.CleanSheets, CleanSheets),
            new(PlayerStatKeys.Goalkeeping.ConcededPer90, Conceded, PerNinety: true),
            new(PlayerStatKeys.Goalkeeping.PenaltiesFaced, "PenaltiesFaced"),
            new(PlayerStatKeys.Goalkeeping.PenaltiesSaved, "PenaltiesSaved")
        ],
        [PlayerStatGroup.Discipline] =
        [
            new(PlayerStatKeys.Discipline.YellowCards, "YellowCards"),
            new(PlayerStatKeys.Discipline.YellowCardsPer90, "YellowCards", PerNinety: true),
            new(PlayerStatKeys.Discipline.RedCards, "RedCards"),
            new(PlayerStatKeys.Discipline.RedCardsPer90, "RedCards", PerNinety: true),
            new(PlayerStatKeys.Discipline.Offsides, "Offsides"),
            new(PlayerStatKeys.Discipline.OffsidesPer90, "Offsides", PerNinety: true)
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
            .Concat([StartingAppearances, SubAppearances, ManOfMatch, OverallAverageRating, Height])
            .Concat(wanted.Contains(PlayerStatGroup.Shooting)
                ? [GameConstants.NonPenaltyExpectedGoals, GameConstants.ExpectedAssists, ShotAttempts, GameConstants.ShotsOnTarget]
                : [])
            .Distinct();
    }
}
