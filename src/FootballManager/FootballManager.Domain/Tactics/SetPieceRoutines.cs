namespace FootballManager.Domain.Tactics;

/// <summary>One choice a routine's spot offers for its instruction, in the game's language; the game disables the ones that don't fit the spot.</summary>
public record RoutineOption(string Label, bool Enabled);

/// <summary>
/// One spot of a routine: an instruction at a rank of a category. The game fills it with the squad's best available player
/// of the category at match time (<see cref="Player"/> is who it would pick now), so a player changes spots by the
/// instruction or rank changing, not by being named.
/// </summary>
public class RoutineSpot
{
    /// <summary>The spot's place in its category (0 is the first: it gets the category's best available player).</summary>
    public int Slot { get; set; }

    /// <summary>The spot's name on the routine's pitch (a1, b2...), as the game labels it.</summary>
    public string? Name { get; set; }

    public SetPiecePerson? Player { get; set; }

    /// <summary>The instruction's label in the game's language; null for a spot with none.</summary>
    public string? Instruction { get; set; }

    public int? InstructionId { get; set; }
    public List<RoutineOption> Options { get; set; } = [];
}

/// <summary>A group of spots filled from one ranking of the squad (aerial threats, creators...).</summary>
public class RoutineCategory
{
    public int Type { get; set; }

    /// <summary>"inTheBox" or "outOfTheBox": where the routine puts its players.</summary>
    public required string Zone { get; set; }

    public List<RoutineSpot> Spots { get; set; } = [];
}

/// <summary>A routine of a set piece: attacking, as the game shows it first.</summary>
public class SetPieceRoutine
{
    /// <summary>The routine's place among the kind's (0 is the first).</summary>
    public int Index { get; set; }

    public string? Name { get; set; }
    public int? Effectiveness { get; set; }
    public SetPiecePerson? Taker { get; set; }
    public List<RoutineCategory> Categories { get; set; } = [];
}

/// <summary>The routines of one kind of set piece.</summary>
public class SetPieceRoutines
{
    public required string Kind { get; set; }
    public int Count { get; set; }
    public int? Max { get; set; }
    public List<SetPieceRoutine> Routines { get; set; } = [];
}
