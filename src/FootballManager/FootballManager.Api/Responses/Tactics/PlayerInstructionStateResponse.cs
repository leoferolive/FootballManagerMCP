namespace FootballManager.Api.Responses.Tactics;

public class PlayerInstructionStateResponse
{
    /// <summary>The group's key, as listed by get_tactic_options.</summary>
    public required string GroupKey { get; set; }

    public string? GroupLabel { get; set; }

    /// <summary>The option held now, as set_tactic takes it; absent when the group is not set (then it is listed only because it's locked).</summary>
    public string? OptionKey { get; set; }

    public string? OptionLabel { get; set; }

    /// <summary>True when the role or position fixes this group: it changes only with the role.</summary>
    public bool Locked { get; set; }
}
