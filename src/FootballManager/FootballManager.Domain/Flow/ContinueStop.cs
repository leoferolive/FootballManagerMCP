namespace FootballManager.Domain.Flow;

/// <summary>Why continue_game stopped (or, for a dry run, why it would not press at all).</summary>
public enum ContinueStop
{
    /// <summary>A dry run that would press: nothing stops it yet.</summary>
    None,

    /// <summary>until=next_step: the one click was made.</summary>
    NextStep,

    /// <summary>The cap on clicks (maxPresses) was reached.</summary>
    MaxPresses,

    /// <summary>until=date: the game reached the date.</summary>
    TargetDate,

    /// <summary>It is the user's match day (the date of the next fixture) or a pre-match screen is open: the tool never enters a match.</summary>
    MatchDay,

    /// <summary>A message the user hasn't read arrived.</summary>
    NewMessage,

    /// <summary>A message needs an answer (ManagerResponseRequiredCount above 0): the game blocks Continue on it.</summary>
    MustRespond,

    /// <summary>The Continue state is NeedAction: a decision is pending.</summary>
    NeedAction,

    /// <summary>A match is being played or the Continue state is one of the match flow's.</summary>
    MatchFlow,

    /// <summary>A Continue state this tool doesn't know to be safe to press in.</summary>
    UnknownState,

    /// <summary>The Continue button is disabled: the game blocks it.</summary>
    Blocked,

    /// <summary>No save is loaded.</summary>
    NoSave,

    /// <summary>The game didn't say something the tool needs to be sure (state, date, fixture, match), so it fails closed.</summary>
    Unreadable,

    /// <summary>The game is processing, saving or waiting: a dry run reports it, an apply waits for it.</summary>
    Busy,

    /// <summary>The game kept processing past the deadline: the tool did not press again.</summary>
    ProcessingTimeout,

    /// <summary>A click showed no effect (no change of state, date or messages) in time: the tool did not press again.</summary>
    NoEffect,

    /// <summary>The whole run took longer than its time budget.</summary>
    TimeBudget,

    /// <summary>The plugin or the game refused the click.</summary>
    Refused,

    /// <summary>The plugin's own Continue rule refused the click ("Continue refused: ...", its text in stopDetail): nothing was pressed and it was not repeated.</summary>
    PluginRefused,

    /// <summary>The client cancelled the request between clicks.</summary>
    Cancelled
}
