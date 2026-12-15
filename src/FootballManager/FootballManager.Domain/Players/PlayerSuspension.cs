namespace FootballManager.Domain.Players;

/// <summary>An active suspension (red card or accumulated yellow cards) in a competition or scope.</summary>
public class PlayerSuspension
{
    /// <summary>Competition or country scope, in the game's display language.</summary>
    public string? Scope { get; set; }

    /// <summary>The game's BanDuration, raw. Not confirmed live whether it is the whole ban or the matches still to serve: read it with <see cref="CountRemaining"/>.</summary>
    public int? BanLength { get; set; }

    /// <summary>The game's BanCountRemaining, raw. Not confirmed live that it is the matches left of an active ban.</summary>
    public int? CountRemaining { get; set; }

    public string? Duration { get; set; }
    public string? Reason { get; set; }
    public string? Description { get; set; }
}
