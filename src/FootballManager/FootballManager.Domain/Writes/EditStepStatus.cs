namespace FootballManager.Domain.Writes;

/// <summary>How one step of a write stands: planned by a dry run, or how it ended once applied.</summary>
public enum EditStepStatus
{
    /// <summary>A dry run's step: nothing was written.</summary>
    Planned,
    Done,

    /// <summary>The game refused it, or what it holds afterwards isn't the target: known not to be applied.</summary>
    Failed,

    /// <summary>Sent, but the game stopped answering or didn't show the change afterwards: whether it was applied isn't known.</summary>
    Unknown,

    /// <summary>Not tried, because an earlier step failed or the request was cancelled (in a dry run, because an earlier step can't be applied).</summary>
    Skipped,

    /// <summary>The game already holds what was asked (a role can set a player instruction itself): nothing to write.</summary>
    Unchanged
}
