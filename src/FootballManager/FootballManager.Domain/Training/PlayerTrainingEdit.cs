namespace FootballManager.Domain.Training;

/// <summary>A change to one player's training; what's left out stays as it is.</summary>
public class PlayerTrainingEdit
{
    public int PlayerId { get; set; }

    /// <summary>An additional focus's id (TrainingOverview.FocusOptions), -1 for none.</summary>
    public long? Focus { get; set; }

    /// <summary>
    /// The position he trains in: an FM code from get_training's positionOptions ("DR"), or "match" for the position
    /// and role he plays in matches (the default). With no role, the role of the position he already trains in.
    /// </summary>
    public string? Position { get; set; }

    /// <summary>The in-possession role he trains for: a key from positionOptions' roles, in <see cref="Position"/> or his own.</summary>
    public string? Role { get; set; }

    /// <summary>An out-of-possession role's id (TrainingOverview.OutOfPossessionRoleOptions), 50 for none.</summary>
    public long? OutOfPossessionRole { get; set; }

    /// <summary>An intensity's or rest period's id (TrainingOverview.IntensityOptions).</summary>
    public long? Intensity { get; set; }
}
