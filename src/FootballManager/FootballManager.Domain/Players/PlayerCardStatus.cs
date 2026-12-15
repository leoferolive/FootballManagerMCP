namespace FootballManager.Domain.Players;

/// <summary>A player's disciplinary card tally and proximity to a suspension in a competition or scope.</summary>
public class PlayerCardStatus
{
    /// <summary>Competition or country scope, in the game's display language.</summary>
    public string? Scope { get; set; }

    public int YellowCards { get; set; }
    public int RedCards { get; set; }
    public int? CardsToNextBan { get; set; }
    public int? BanThreshold { get; set; }

    /// <summary>Set when one card away from an automatic suspension (decided by the number of cards left, not by the game's text).</summary>
    public string? Warning { get; set; }
}
