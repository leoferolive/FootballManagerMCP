namespace FootballManager.Domain.Training;

/// <summary>A player's planned or applied training change.</summary>
public class PlayerTrainingChange
{
    public int PlayerId { get; set; }
    public string Name { get; set; } = string.Empty;
    public OptionChange? Focus { get; set; }
    public OptionChange? Intensity { get; set; }

    /// <summary>The training position and in-possession role, as "DR: Lateral Invertido" or "match" (ids aren't used).</summary>
    public OptionChange? PositionRole { get; set; }

    /// <summary>What a planned <see cref="PositionRole"/> sets: the position code (or "match") and the role key.</summary>
    public string? TargetPosition { get; set; }

    public string? TargetRole { get; set; }
    public OptionChange? OutOfPossessionRole { get; set; }
}
