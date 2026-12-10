namespace FootballManager.Infrastructure.Constants;

// The game's paths to the promises the user's manager has made. The manager holds two lists, active and completed, each
// with every promise (to players, to other managers who lend a player, to the board) as one record; read with the
// user's manager and team as contexts (verified live, FM27 27.2.0). "Promiser" is the game's name for the person the
// promise was made to. A promise without a measurable target leaves the "RequiredTarget" values pending, which is not an error.
internal static class PromiseConstants
{
    public const string ActiveList = "HumanActivePromisesMadeList";
    public const string CompletedList = "HumanCompletedPromisesMadeList";

    public const string RecipientId = "InteractionPromisePromiser.UniqueId";
    public const string RecipientName = "InteractionPromisePromiser.Name";
    public const string RecipientIsPlayer = "InteractionPromisePromiser.IsPlayer";
    public const string Title = "InteractionPromiseTitle";
    public const string Description = "InteractionPromiseDescription";
    public const string StartDate = "StartDate";
    public const string EndDate = "EndDate";
    public const string DaysRemaining = "InteractionPromiseDaysRemaining";
    public const string TimePassedPercent = "InteractionPromiseTimePassedPercentage";
    public const string TimeLeft = "InteractionPromiseDurationText";
    public const string Status = "InteractionPromiseStatusText";
    public const string ProgressFlag = "InteractionPromiseProgressFlag";
    public const string StatusIcon = "InteractionPromiseStatusIcon";
    public const string HasTarget = "HasTarget";
    public const string TargetTitle = "InteractionPromiseRequiredTargetTitle";
    public const string TargetProgress = "InteractionPromiseRequiredTargetProgressString";
    public const string TargetCurrent = "InteractionPromiseRequiredTargetCurrentValue";
    public const string TargetGoal = "InteractionPromiseRequiredTargetTargetValue";

    public static readonly string[] Properties =
    [
        RecipientId, RecipientName, RecipientIsPlayer, Title, Description, StartDate, EndDate, DaysRemaining, TimePassedPercent,
        TimeLeft, Status, ProgressFlag, StatusIcon, HasTarget, TargetTitle, TargetProgress, TargetCurrent, TargetGoal
    ];

    // A squad player's happiness: what he is unhappy about (the game's list, empty when nothing) and its areas, each a
    // record { Severity, Description, ... } (0 content; verified live, FM27 27.2.0).
    public const string Negatives = "HappinessNegatives";
    public const string PlayingTime = "HappinessPlayingTime";
    public const string Club = "HappinessClub";
    public const string Management = "HappinessManagement";
    public const string Treatment = "HappinessTreatment";

    public static readonly string[] SquadProperties = [GameConstants.UniqueId, GameConstants.Name, Negatives, PlayingTime, Club, Management, Treatment];
}
