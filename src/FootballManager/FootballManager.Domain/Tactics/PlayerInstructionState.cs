namespace FootballManager.Domain.Tactics;

/// <summary>
/// One player instruction group of a lineup slot in one phase: the option held now (key and label, null when none is
/// set) and whether the role or position fixes it. Keys are the ones tactic edits take.
/// </summary>
public class PlayerInstructionState
{
    public required string GroupKey { get; set; }
    public string? GroupLabel { get; set; }

    /// <summary>The option's key; null when the group is not set.</summary>
    public string? OptionKey { get; set; }

    public string? OptionLabel { get; set; }

    /// <summary>True when the role or position sets this group and it can't be changed without changing the role.</summary>
    public bool Locked { get; set; }
}
