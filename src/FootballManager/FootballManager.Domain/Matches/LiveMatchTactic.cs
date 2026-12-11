using FootballManager.Domain.Tactics;

namespace FootballManager.Domain.Matches;

/// <summary>The tactic the user's team is playing in the match now (mentality, shape, instructions, roles), not the one saved before it.</summary>
public class LiveMatchTactic
{
    /// <summary>The tactic's name as the game shows it.</summary>
    public string? Name { get; set; }

    /// <summary>The mentality's key, as set_tactic takes it (e.g. "Cautious").</summary>
    public string? Mentality { get; set; }

    /// <summary>The mentality in the game's display language.</summary>
    public string? MentalityName { get; set; }

    public LiveMatchFormation? FormationInPossession { get; set; }
    public LiveMatchFormation? FormationOutOfPossession { get; set; }

    /// <summary>Substitutions the user may still make; null when the game didn't say.</summary>
    public int? SubstitutionsRemaining { get; set; }

    /// <summary>Stoppages (the match's pauses for changes) still allowed; null when the game didn't say.</summary>
    public int? StoppagesRemaining { get; set; }

    /// <summary>The team instructions by key (e.g. "PassingDirectness"), each the key of the option held; null for none set.</summary>
    public Dictionary<string, string?> TeamInstructions { get; set; } = [];

    /// <summary>The players on the pitch now, by the tactic's slots. A slot taken by a substitute shows him with his position in possession only
    /// (no role, no out-of-possession entry; the game doesn't send them) and a warning says so. The slot of a player sent off and not
    /// replaced is left out, so there can be fewer than eleven.</summary>
    public List<LiveMatchLineupSlot> Lineup { get; set; } = [];
}

public class LiveMatchFormation
{
    public string? Name { get; set; }

    /// <summary>The formation's key as set_tactic takes it; null for a custom shape.</summary>
    public string? Key { get; set; }
}

public class LiveMatchLineupSlot
{
    public int Slot { get; set; }
    public string? Player { get; set; }
    public LiveMatchRole? InPossession { get; set; }
    public LiveMatchRole? OutOfPossession { get; set; }

    /// <summary>True when the game sent no position or role for the slot and no substitute explains it (data mid-update, #143). Null otherwise.</summary>
    public bool? Uncertain { get; set; }
}

public class LiveMatchRole
{
    public TacticalPosition? Position { get; set; }

    /// <summary>The role's key as set_tactic takes it (e.g. "Stopper").</summary>
    public string? Role { get; set; }
}
