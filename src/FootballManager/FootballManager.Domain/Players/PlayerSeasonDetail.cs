namespace FootballManager.Domain.Players;

/// <summary>A player's season in the stat groups asked for, all competitive matches for the club together.</summary>
public class PlayerSeasonDetail
{
    public required PlayerUsage Usage { get; set; }

    /// <summary>Group to stat name to value, per 90 minutes unless the name says otherwise; a group the game doesn't track for him is absent.</summary>
    public Dictionary<PlayerStatGroup, Dictionary<string, double>> Groups { get; set; } = [];
}
