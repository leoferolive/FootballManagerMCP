namespace FootballManager.Domain.Teams;

/// <summary>A player suspended in some competition. The texts are the game's, in its language.</summary>
public class BannedPlayer
{
    public int? PlayerId { get; set; }
    public string? Name { get; set; }
    public string? Reason { get; set; }

    /// <summary>Matches left to serve: the number to compare.</summary>
    public int? MatchesRemaining { get; set; }

    /// <summary>Which matches the ban covers, as the game words it.</summary>
    public string? Scope { get; set; }
}
