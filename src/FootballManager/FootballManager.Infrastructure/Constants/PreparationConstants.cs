namespace FootballManager.Infrastructure.Constants;

// What the game's Medical Centre and opposition report read on players and teams.
internal static class PreparationConstants
{
    // A player's Medical Centre figures. The labels and notes are the game's text in its language: passed through,
    // never compared.
    public const string ConditionLabel = "ConditionString";
    public const string SharpnessLabel = "SharpnessStatusDescription";
    public const string Fatigue = "Fatigue";
    public const string MatchLoad = "MatchLoadDescription";
    public const string InjuryRisk = "OverallInjuryRisk";
    public const string InjuryRiskReason = "InjuryRiskFactorReason";
    public const string InjuryRiskNote = "InjuryRiskOverview";
    public const string CurrentInjury = "CurrentInjury";
    public const string InjuryIsRecurring = "CurrentInjuryIsRecurring";

    public static readonly string[] FitnessPaths =
    [
        GameConstants.UniqueId, GameConstants.Name, GameConstants.Condition, ConditionLabel, GameConstants.Sharpness,
        SharpnessLabel, Fatigue, MatchLoad, InjuryRisk, InjuryRiskReason, InjuryRiskNote, GameConstants.IsInjured,
        CurrentInjury, InjuryIsRecurring
    ];

    // The opposition report's overview. Strengths and weaknesses are filled only once the user's scouts have
    // reported on the team.
    public const string Strengths = "ScoutReportStrengths";
    public const string Weaknesses = "ScoutReportWeaknesses";
    public const string Assessment = "NextOppositionThreatLevelAssessment";
    public const string KeyPlayerId = "KeyPlayer.UniqueId";
    public const string KeyPlayerName = "KeyPlayer.Name";
    public const string ReportScout = "TeamReportProvider.Name";

    // Team news: the injured (a list of people), who is due back, and bans in every competition.
    public const string InjuryList = "CurrentInjuryList";
    public const string ReturnsNote = "InjuryExpectedReturnsNextFixtureString";
    public const string Bans = "AllCompsActiveBans";
    public const string BannedPlayer = "player";
    public const string InjuryDescription = "CurrentInjury.InjuryDescription";
    public const string InjuryReturn = "CurrentInjury.InjuryDurationLong";
    public const string InjuryReturnDays = "CurrentInjury.InjuryReturnDays";

    public static readonly string[] ReportPaths =
        [Strengths, Weaknesses, Assessment, KeyPlayerId, KeyPlayerName, ReportScout, ReturnsNote, Bans];

    public static readonly string[] InjuredPaths =
        [GameConstants.UniqueId, GameConstants.Name, GameConstants.Positions, InjuryDescription, InjuryReturn, InjuryReturnDays];
}
