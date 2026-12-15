namespace FootballManager.Api.Responses.Fitness;

/// <summary>The user's first team as the Medical Centre sees it, highest injury risk first.</summary>
public class SquadFitnessResponse
{
    public string TeamName { get; set; } = string.Empty;
    public List<PlayerFitnessResponse> Players { get; set; } = [];

    /// <summary>What is missing or uncertain, to pass on to the user.</summary>
    public List<string>? Warnings { get; set; }
}
