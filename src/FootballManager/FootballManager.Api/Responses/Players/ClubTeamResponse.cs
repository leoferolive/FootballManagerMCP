namespace FootballManager.Api.Responses.Players;

public class ClubTeamResponse
{
    public int Id { get; set; }

    /// <summary>The slot of the club: first, reserves, youth, youth3, youth4 or youth5. Pass it (or the id) as get_squad's squad.</summary>
    public required string Key { get; set; }

    /// <summary>The team's name as the game writes it, in the display language.</summary>
    public required string Name { get; set; }
    public string? League { get; set; }
    public int? PlayerCount { get; set; }
    public bool IsFirstTeam { get; set; }
}
