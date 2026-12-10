namespace FootballManager.Domain.Tactics.Editing;

/// <summary>The whole ordered list of takers of one kind and foot, by FM id; the first is the main taker.</summary>
public class TakerListChange
{
    /// <summary>One of <see cref="SetPieceKinds.WithTakers"/>.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>"left" or "right": the foot of the takers in the list.</summary>
    public string Foot { get; set; } = string.Empty;

    public List<int> Players { get; set; } = [];
}

/// <summary>Asks the game's set-piece coach or assistant to fill the takers of a kind.</summary>
public class AssistantChange
{
    public string Kind { get; set; } = string.Empty;

    /// <summary>"left", "right" or "both": the feet whose lists are filled.</summary>
    public string Feet { get; set; } = string.Empty;
}

/// <summary>Sets the instruction of one spot of a routine, by its label in the game's language.</summary>
public class InstructionChange
{
    /// <summary>One of <see cref="SetPieceKinds.WithRoutines"/>.</summary>
    public string Kind { get; set; } = string.Empty;

    public int Routine { get; set; }
    public int Category { get; set; }
    public int Slot { get; set; }
    public string Instruction { get; set; } = string.Empty;
}

/// <summary>
/// Drags one spot of a routine onto another: the spot goes to the other's category and the game picks its rank. Spots are
/// rank entries (an instruction at a rank) the game fills from the category's ranking of the squad, not players.
/// </summary>
public class SpotMove
{
    public string Kind { get; set; } = string.Empty;
    public int Routine { get; set; }
    public int FromCategory { get; set; }
    public int FromSlot { get; set; }
    public int ToCategory { get; set; }
    public int ToSlot { get; set; }
}

/// <summary>What to change in the set pieces; anything left out stays as it is.</summary>
public class SetPieceChanges
{
    public List<TakerListChange> Takers { get; set; } = [];
    public List<AssistantChange> Assistant { get; set; } = [];

    /// <summary>The penalty order by FM id; may name only the first ones, the rest follow in their order.</summary>
    public List<int>? PenaltyOrder { get; set; }

    public List<InstructionChange> Instructions { get; set; } = [];
    public List<SpotMove> Moves { get; set; } = [];
}

/// <summary>A set-piece edit: the steps it takes, in order, and what they did or would do.</summary>
public class SetPieceEdit
{
    public bool Applied { get; set; }
    public List<TacticEditStep> Steps { get; set; } = [];
    public List<string> Notes { get; set; } = [];

    public FootballManager.Domain.Writes.StepCounts Counts =>
        FootballManager.Domain.Writes.StepCounts.Of(Steps.Select(step => step.Status));

    public string Summary => Counts.Describe();
    public bool AnyWritten => Counts.AnyWritten;
}
