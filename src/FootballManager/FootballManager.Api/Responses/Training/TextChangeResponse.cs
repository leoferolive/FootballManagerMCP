namespace FootballManager.Api.Responses.Training;

/// <summary>A change between two texts the game has no id for (a training position and role).</summary>
public class TextChangeResponse
{
    public string? From { get; set; }
    public string? To { get; set; }

    /// <summary>Once applied: whether the game shows the change.</summary>
    public bool? Done { get; set; }
}
