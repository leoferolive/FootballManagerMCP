namespace FootballManager.Api.Responses.Players;

public class ClubTeamsResponse
{
    public List<ClubTeamResponse> Teams { get; set; } = [];

    /// <summary>Left out when there's nothing to say.</summary>
    public List<string>? Warnings { get; set; }
}
