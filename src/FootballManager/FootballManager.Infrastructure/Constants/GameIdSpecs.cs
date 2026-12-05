namespace FootballManager.Infrastructure.Constants;

internal enum IdKind
{
    /// <summary>A FM.GamePlugin.ActionID, by its name; the number goes in the player's menu.</summary>
    ActionId,

    /// <summary>A FM.GamePlugin.InteropEventIDs, by its name; the number identifies an event in the menu's answers.</summary>
    EventId,

    /// <summary>An event sent by name: only checked for existing in FM.GamePlugin.InteropEventIDs.</summary>
    EventName,

    /// <summary>A property whose name more than one id shares, so it's sent as "#id"; resolved in the property set.</summary>
    FieldId,

    /// <summary>A property name sent as it is: only checked for existing in the property set.</summary>
    PropertyName,

    /// <summary>A number the game has no name for: it can't be checked by name.</summary>
    Constant
}

/// <summary>One id MCPFM sends to the game. <paramref name="Expected"/> is the number it had on 27.1.1.2511875.</summary>
internal sealed record IdSpec(string Name, IdKind Kind, long? Expected, bool UsedByWrites, string? Note = null);

// Every id the code sends that the game can be asked about, or that it can't (so the report says so). Add an id here
// when a new one goes into a *Constants.cs: the report is how a game patch that renumbers it is noticed.
internal static class GameIdSpecs
{
    private const string NoName = "The game has no name for it; check it by hand after a game update.";

    public static readonly IReadOnlyList<IdSpec> All =
    [
        ..Enum.GetValues<Domain.Scouting.PlayerMenuAction>().Select(action => new IdSpec(
            ScoutingConstants.ActionNameOf(action), IdKind.ActionId, ScoutingConstants.ActionIdOf(action), UsedByWrites: true)),
        new(ScoutingConstants.DoActionEvent, IdKind.EventId, ScoutingConstants.DoActionEventId, UsedByWrites: true),

        new(TrainingConstants.CardDateName, IdKind.FieldId, TrainingConstants.CardDateId, UsedByWrites: true),
        new(TrainingConstants.FocusTypeName, IdKind.FieldId, TrainingConstants.FocusTypeId, UsedByWrites: true),
        new(TrainingConstants.FocusRowField, IdKind.PropertyName, null, UsedByWrites: true),
        new(TrainingConstants.FocusChoicesField, IdKind.PropertyName, null, UsedByWrites: true),
        new("SessionIndex", IdKind.PropertyName, null, UsedByWrites: true),

        ..new[]
        {
            ScoutingConstants.CreateShortlistEvent, ScoutingConstants.ConfirmFocusEvent, ScoutingConstants.CancelFocusEvent,
            ScoutingConstants.SelectPositionEvent, ScoutingConstants.AbilityStepEvent, ScoutingConstants.PotentialStepEvent,
            ScoutingConstants.RefreshTablesEvent, ScoutingConstants.RemoveFocusEvent, ScoutingConstants.DeleteFocusEvent,
            TrainingConstants.BeginSessionEdit, TrainingConstants.SelectSession, TrainingConstants.ConfirmSession,
            TrainingConstants.CommitSessionEdit, TrainingConstants.FocusEvent, TrainingConstants.IntensityEvent,
            TacticConstants.PickPlayerEvent, TacticConstants.SwitchSlotEvent
        }.Select(name => new IdSpec(name, IdKind.EventName, null, UsedByWrites: true)),

        new("CompetitionConstants.StatIds", IdKind.Constant, null, UsedByWrites: false,
            "The competition stats' ids are a native enum with no managed names (found by reading each id's table header)."),
        new("LineupMover.DragDropExtraData3", IdKind.Constant, 1, UsedByWrites: true,
            "Its meaning is unknown (it may be the tactic slot index); in the plugin. " + NoName),
        new("TrainingConstants.Holidays", IdKind.Constant, TrainingConstants.Holidays, UsedByWrites: false, NoName),
        new("TrainingConstants.MatchEvent", IdKind.Constant, TrainingConstants.MatchEvent, UsedByWrites: false, NoName),
        new("TacticConstants.TeamInstructionIdCount", IdKind.Constant, TacticConstants.TeamInstructionIdCount, UsedByWrites: false, NoName),
        new("TacticConstants.PlayerInstructionGroupCount", IdKind.Constant, TacticConstants.PlayerInstructionGroupCount, UsedByWrites: false, NoName)
    ];
}
