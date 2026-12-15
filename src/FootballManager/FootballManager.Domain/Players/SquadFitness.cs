namespace FootballManager.Domain.Players;

/// <summary>The user's first team as the Medical Centre sees it, highest injury risk first.</summary>
public class SquadFitness
{
    public string TeamName { get; set; } = string.Empty;
    public List<PlayerFitness> Players { get; set; } = [];

    /// <summary>What is missing or uncertain, to pass on to the user.</summary>
    public List<string> Warnings { get; set; } = [];
}
