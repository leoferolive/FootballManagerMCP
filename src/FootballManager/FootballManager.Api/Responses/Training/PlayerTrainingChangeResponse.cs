namespace FootballManager.Api.Responses.Training;

public class PlayerTrainingChangeResponse
{
    public int PlayerId { get; set; }
    public string Name { get; set; } = string.Empty;
    public OptionChangeResponse? Focus { get; set; }
    public OptionChangeResponse? Intensity { get; set; }

    /// <summary>The training position and in-possession role, as "DR: Lateral Invertido" (or "match"), from and to.</summary>
    public OptionChangeResponse? PositionRole { get; set; }
    public OptionChangeResponse? OutOfPossessionRole { get; set; }
}
