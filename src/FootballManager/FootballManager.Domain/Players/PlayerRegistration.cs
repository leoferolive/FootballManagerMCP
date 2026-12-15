namespace FootballManager.Domain.Players;

/// <summary>A squad player's registration status in a competition.</summary>
public class PlayerRegistration
{
    public int CompetitionId { get; set; }
    public required string Competition { get; set; }
    public RegistrationStatus Status { get; set; }

    /// <summary>True when this is the competition of the club's next match (read from the game by id); false when it isn't or wasn't read.</summary>
    public bool IsNextMatchCompetition { get; set; }
}
