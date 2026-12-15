namespace FootballManager.Domain.Players;

/// <summary>An active suspension (red card or accumulated yellow cards) in a competition or scope.</summary>
public class PlayerSuspension
{
    /// <summary>Competition or country scope, in the game's display language.</summary>
    public string? Scope { get; set; }

    public int? MatchesRemaining { get; set; }
    public string? Duration { get; set; }
    public string? Reason { get; set; }
    public string? Description { get; set; }
}
