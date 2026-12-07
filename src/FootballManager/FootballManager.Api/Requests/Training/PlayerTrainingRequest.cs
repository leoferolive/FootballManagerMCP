namespace FootballManager.Api.Requests.Training;

public class PlayerTrainingRequest
{
    /// <summary>The player's FM id, as get_training lists him.</summary>
    public int PlayerId { get; set; }

    /// <summary>An additional focus's id from get_training's focusOptions, -1 for none.</summary>
    public long? Focus { get; set; }

    /// <summary>The position to train in: an FM code from get_training's positionOptions ("DR"), or "match" for the one he plays in matches.</summary>
    public string? Position { get; set; }

    /// <summary>The in-possession role to train for: a key from positionOptions' roles (in Position, or his own position).</summary>
    public string? Role { get; set; }

    /// <summary>An out-of-possession role's id from get_training's outOfPossessionRoleOptions, 50 for none.</summary>
    public long? OutOfPossessionRole { get; set; }

    /// <summary>An intensity's or rest period's id from get_training's intensityOptions.</summary>
    public long? Intensity { get; set; }
}
