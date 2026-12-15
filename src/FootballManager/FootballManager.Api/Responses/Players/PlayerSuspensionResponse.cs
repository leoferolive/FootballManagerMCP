namespace FootballManager.Api.Responses.Players;

/// <summary>An active suspension for a squad player.</summary>
public class PlayerSuspensionResponse
{
    public string? Scope { get; set; }
    public int? MatchesRemaining { get; set; }
    public string? Duration { get; set; }
    public string? Reason { get; set; }
    public string? Description { get; set; }
}
