namespace FootballManager.Domain.Matches;

/// <summary>One side of a match in progress.</summary>
public class LiveMatchTeam
{
    public required string Name { get; set; }
    public bool IsHuman { get; set; }

    /// <summary>The team's league position as the game writes it (e.g. "3º"), for league matches.</summary>
    public string? LeaguePosition { get; set; }

    public int YellowCards { get; set; }
    public int RedCards { get; set; }

    /// <summary>Sums of the players' numbers.</summary>
    public required LiveMatchStats Stats { get; set; }

    /// <summary>On the pitch first (goalkeeper to forwards), then the bench, then those who left the pitch.</summary>
    public List<LiveMatchPlayer> Players { get; set; } = [];
}
