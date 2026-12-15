namespace FootballManager.Api.Responses.Players;

/// <summary>A player's registration status (Registered, Unregistered, Exempt) in one competition.</summary>
public class PlayerRegistrationResponse
{
    public int CompetitionId { get; set; }
    public required string Competition { get; set; }
    public required string Status { get; set; }

    /// <summary>Only sent when true: this is the competition of the club's next match.</summary>
    public bool? IsNextMatchCompetition { get; set; }
}
