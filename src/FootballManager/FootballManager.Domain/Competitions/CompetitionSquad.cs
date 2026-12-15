namespace FootballManager.Domain.Competitions;

/// <summary>One of a competition's teams and its players, each with his contract.</summary>
public class CompetitionSquad
{
    public int TeamId { get; set; }
    public required string TeamName { get; set; }
    public List<ContractedPlayer> Players { get; set; } = [];

    /// <summary>Players the game left unanswered even after the squad was read again: not in <see cref="Players"/>.</summary>
    public int PlayersLeftOut { get; set; }
}
