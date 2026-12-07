namespace FootballManager.Infrastructure.Constants;

// The team's training, read as the game's training screens read it. The user's training calendar, with today's date as
// its "Date" context, lists this week and the next (WeeksOverview) and the session types by category. The training
// squad's players each have a PlayerTraining record; the individual training screen reads it with the user's manager as
// the "Judge" context, without which the additional focus and the out-of-possession role aren't answered.
internal static class TrainingConstants
{
    public const string Calendar = "TrainingCalendar";
    public const string DateContext = "Date";
    public const string Today = "game/CurrentGameDate";
    public const string Weeks = "WeeksOverview";

    // The current week's schedule; the weeks' own names come back empty.
    public const string Schedule = "TrainingScheduleName";
    public const string Categories = "TrainingSessionCategoryOnlyDropdown";
    public const string CategoryContext = "TrainingSessionCategory";
    public const string CategorySessions = "TrainingSessionsForCategoryDropdown";
    public const int FirstCategory = 0;
    public const int LastCategory = 4;

    // A day's events are its sessions and, on a match day, the fixture (a calendar event of its own).
    public const int MatchEvent = 1001;

    // A session's card: the day's date, the session's place and type. "Date" and "IndividualTrainingType" are names the
    // game gives to more than one id, so the card goes by the property's id: resolved by name in the property set
    // (GameIds), the number below being what it was on 27.1.1.2511875.
    public const string CardDateName = "Date";
    public const uint CardDateId = 1131498817;
    public const string FocusTypeName = "IndividualTrainingType";
    public const uint FocusTypeId = 1916366156;

    public const string BeginSessionEdit = "EventFmxBeginTrainingWeekEditFromCard";
    public const string SelectSession = "EventFmxSelectTrainingSession";
    public const string ConfirmSession = "EventFmxConfirmTrainingSessionFromCard";
    public const string CommitSessionEdit = "EventFmxCommitTrainingWeekFromCard";

    public const string Squad = "Team.TeamTraining.TrainingSquad";
    public const string JudgeContext = "Judge";
    public const string Manager = "Team.Manager";
    public const string PlayerTraining = "PlayerTraining";

    public const string Position = "PlayerTraining.TrainingPosition.Position";
    public const string PositionCanEdit = "PlayerTraining.TrainingPosition.CanEdit";
    public const string PositionHumanControlled = "PlayerTraining.TrainingPosition.HumanControlled";
    public const string PositionChoice = "PlayerTraining.TrainingPosition.NewPositionAndRoleRow.PropertyValue";
    public const string RoleId = "PlayerTraining.TrainingPosition.TargetRole.TacticsRoleID";
    public const string RoleName = "PlayerTraining.TrainingPosition.TargetRole.TacticsRoleName";
    public const string OutOfPossessionRole = "PlayerTraining.OOPTraining.IndividualOOPTrainingRoleRow";
    public const string OutOfPossessionCanEdit = "PlayerTraining.OOPTraining.CanEdit";
    public const string OutOfPossessionHumanControlled = "PlayerTraining.OOPTraining.HumanControlled";
    public const string OutOfPossessionList = "PlayerTraining.OOPTraining.PossibleIndividualOOPTrainingRoles";
    public const string Focus = "PlayerTraining.AdditionalFocus.IndividualTrainingTypeRow";
    public const string FocusCanEdit = "PlayerTraining.AdditionalFocus.CanEdit";
    public const string FocusHumanControlled = "PlayerTraining.AdditionalFocus.HumanControlled";
    public const string Intensity = "PlayerTraining.TrainingIntensityOrRest.IndividualTrainingIntensityRow";
    public const string IntensityAutomatic = "PlayerTraining.TrainingIntensityOrRest.IndividualTrainingIntensityAutoSelected";
    public const string IntensityCanEdit = "PlayerTraining.TrainingIntensityOrRest.CanEdit";
    public const string RestDays = "PlayerTraining.TrainingIntensityOrRest.RestDaysRemaining";
    public const string Rating = "PlayerTraining.TrainingRating";
    public const string Workload = "PlayerTraining.Workload";
    public const string FocusList = "PlayerTraining.IndividualTrainingAdditionalFocusList";
    public const string IntensityList = "PlayerTraining.IndividualTrainingIntensityList";

    public static readonly string[] PlayerProperties =
    [
        GameConstants.UniqueId, GameConstants.Name, Position, PositionCanEdit, PositionHumanControlled, PositionChoice, RoleId, RoleName, OutOfPossessionRole, OutOfPossessionCanEdit,
        OutOfPossessionHumanControlled, OutOfPossessionList, Focus, FocusCanEdit, FocusHumanControlled, Intensity, IntensityAutomatic, IntensityCanEdit, RestDays, Rating, Workload,
        FocusList, IntensityList
    ];

    // An out-of-possession role goes as the OOP record with the new row in it (the dropdown's row alone does nothing, as
    // with the focus): the record's flags as they are and the row picked from the player's own roles by its id. The
    // roles are in groups (defenders, midfielders, forwards) after the unset row (TrainingService.NoOutOfPossessionRole). The
    // record's other fields (the role itself, its list) are left out: the game takes the row.
    public const string OutOfPossessionEvent = "EventFmxPlayerOOPTrainingRoleChanged";
    public const string OutOfPossessionRecord = "OOPTraining";
    public const string OutOfPossessionRowField = "IndividualOOPTrainingRoleRow";
    public const string OutOfPossessionRows = "OOPTraining.PossibleIndividualOOPTrainingRoles";

    public static readonly string[] OutOfPossessionFlags = ["CanEdit", "Available", "HumanControlled", "EventData", "UnavailableReason"];

    // A position and role go as the player's TrainingPosition record, as it is, with the new row in
    // NewPositionAndRoleRow: the dropdown's entry whole (its label and the role's record), found by position and
    // index in the player's own list. "As in matches" is the list's first row. Recorded from the game's own dropdown.
    public const string PositionEvent = "EventFmxPlayerTrainingPositionChanged";
    public const string PositionRecord = "TrainingPosition";
    public const string PositionRowField = "NewPositionAndRoleRow";
    public const string PositionRows = "IndividualTrainingPositionList";

    public static readonly string[] PositionFields =
    [
        "CanEdit", "DefaultTrainingPosition", "EventData", "HumanControlled", "NewPosition", "NewPositionAndRole",
        "NewPositionString", "NewPositionSuitability", "NewPositionSuitabilityString", "NewRole", "Position", "SortValue",
        "TargetRole"
    ];

    // A training position "as in matches", the default; and the label of an unset choice (no focus, no role).
    public const long MatchPosition = 0;
    public const string Unset = "---";

    // A focus goes as the player's whole focus record with the new row in it, its fields in the game's order (the
    // dropdown's row alone does nothing); IndividualTrainingType goes by its id (see FocusTypeName).
    public const string FocusEvent = "EventFmxPlayerTrainingFocusChanged";
    public const string FocusRecord = "AdditionalFocus";
    public const string FocusRowField = "IndividualTrainingTypeRow";
    public const string FocusRows = "IndividualTrainingAdditionalFocusList";

    public static (string Field, string Source)[] FocusFields(string focusTypeField)
    {
        return
        [
            ("CanEdit", "CanEdit"), ("Available", "Available"), ("HumanControlled", "HumanControlled"),
            ("EventData", "EventData"), ("UnavailableReason", "UnavailableReason"), (focusTypeField, FocusTypeName)
        ];
    }

    public const string FocusChoicesField = "PossibleIndividualTrainingTypes";

    // An intensity goes as the dropdown's row; rest periods are rows under "no work", which the selector finds too. The
    // same dropdown sends a player on holiday (a submenu of 1 to 4 weeks), which isn't training: it's left out.
    public const string IntensityEvent = "EventFmxPlayerTrainingIntensityLevelChanged";
    public const string IntensityRows = "IndividualTrainingIntensityList";
    public const long Holidays = 19;

    public static string PlayerTrainingOf(int playerId)
    {
        return $"{Squad}[{GameConstants.UniqueId}={playerId}].{PlayerTraining}";
    }
}
