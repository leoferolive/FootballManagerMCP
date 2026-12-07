namespace FootballManager.Api.Responses.Matches;

public class LiveMatchTeamResponse
{
    public required string Name { get; set; }

    /// <summary>Whether this is the user's team.</summary>
    public bool IsHuman { get; set; }

    /// <summary>As the game writes it (e.g. "3º"), for league matches.</summary>
    public string? LeaguePosition { get; set; }

    public int YellowCards { get; set; }
    public int RedCards { get; set; }

    /// <summary>Sums of the team's players' numbers (the game keeps no team totals while a match is live).</summary>
    public required LiveMatchStatsResponse Stats { get; set; }

    /// <summary>On the pitch first (goalkeeper to forwards), then the bench, then those who left. Left out when players weren't asked for.</summary>
    public List<LiveMatchPlayerResponse>? Players { get; set; }
}
