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
}
