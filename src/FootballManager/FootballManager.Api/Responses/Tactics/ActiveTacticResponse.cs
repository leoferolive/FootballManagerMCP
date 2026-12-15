namespace FootballManager.Api.Responses.Tactics;

public class ActiveTacticResponse
{
    public string? InPossessionFormation { get; set; }
    public string? OutOfPossessionFormation { get; set; }

    /// <summary>The game's identifier, as set_tactic takes it; absent for a custom shape.</summary>
    public string? InPossessionFormationKey { get; set; }

    public string? OutOfPossessionFormationKey { get; set; }
    public string? Mentality { get; set; }
    public string? MentalityKey { get; set; }
    public string? Style { get; set; }
    public string? StyleKey { get; set; }

    /// <summary>Team instruction key to the chosen option's key (e.g. "Tempo": "MuchHigherTempo").</summary>
    public Dictionary<string, string?> TeamInstructions { get; set; } = [];

    public List<LineupPositionResponse> Lineup { get; set; } = [];

    /// <summary>True when the game has no player picked for any of the eleven slots (no selection): their names are empty because there is no selection.</summary>
    public bool NoLineupSelected { get; set; }

    /// <summary>
    /// The substitutes in the bench's order, as set_tactic's bench takes them (playerIds in this order); empty when none is picked;
    /// null when the game didn't answer (a warning says so). A place held by a player outside the first-team squad keeps its index and carries a note.
    /// </summary>
    public List<BenchPlaceResponse>? Bench { get; set; }
}

public class BenchPlaceResponse
{
    /// <summary>The game's matchday squad index: 11 for the first bench place, one more for each next.</summary>
    public int Index { get; set; }

    /// <summary>Absent for an empty place.</summary>
    public int? PlayerId { get; set; }

    public string? PlayerName { get; set; }

    /// <summary>Present when the place is held but its player can't be named, e.g. "not in the first-team squad".</summary>
    public string? Note { get; set; }
}
