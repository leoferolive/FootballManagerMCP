namespace FootballManager.Api.Responses.Matches;

/// <summary>The tactic in use in the match now: what the user changed in it during the match is here, not in get_tactics.</summary>
public class LiveMatchTacticResponse
{
    /// <summary>The tactic's name as the game shows it.</summary>
    public string? Name { get; set; }

    /// <summary>The mentality's key, as set_tactic takes it (e.g. "Cautious").</summary>
    public string? Mentality { get; set; }

    /// <summary>The mentality in the game's display language.</summary>
    public string? MentalityName { get; set; }

    public LiveMatchFormationResponse? FormationInPossession { get; set; }
    public LiveMatchFormationResponse? FormationOutOfPossession { get; set; }

    /// <summary>Substitutions the user may still make.</summary>
    public int? SubstitutionsRemaining { get; set; }

    /// <summary>Stoppages (pauses for changes) still allowed.</summary>
    public int? StoppagesRemaining { get; set; }

    /// <summary>The team instructions by key; a key with no value has none set.</summary>
    public Dictionary<string, string?>? TeamInstructions { get; set; }

    /// <summary>The eleven on the pitch now, by slot of the tactic, with each phase's position and role.</summary>
    public List<LiveMatchLineupSlotResponse>? Lineup { get; set; }
}

public class LiveMatchFormationResponse
{
    public string? Name { get; set; }

    /// <summary>The formation's key as set_tactic takes it; left out for a custom shape.</summary>
    public string? Key { get; set; }
}

public class LiveMatchLineupSlotResponse
{
    public int Slot { get; set; }
    public string? Player { get; set; }
    public LiveMatchRoleResponse? InPossession { get; set; }
    public LiveMatchRoleResponse? OutOfPossession { get; set; }

    /// <summary>True when the game sent no position or role for the slot and no substitute explains it (the tactic and the players list disagree: ask again). Left out otherwise.</summary>
    public bool? Uncertain { get; set; }
}

public class LiveMatchRoleResponse
{
    /// <summary>The position as FM writes it, e.g. "DCL".</summary>
    public string? Position { get; set; }

    /// <summary>The role's key as set_tactic takes it.</summary>
    public string? Role { get; set; }
}
