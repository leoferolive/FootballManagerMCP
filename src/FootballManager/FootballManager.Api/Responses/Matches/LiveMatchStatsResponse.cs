namespace FootballManager.Api.Responses.Matches;

/// <summary>A player's numbers in the match so far; for a team, the sums of its players'.</summary>
public class LiveMatchStatsResponse
{
    public int Shots { get; set; }
    public int ShotsOnTarget { get; set; }
    public double ExpectedGoals { get; set; }
    public int PassesAttempted { get; set; }
    public int PassesCompleted { get; set; }

    /// <summary>Left out until a pass was attempted.</summary>
    public int? PassCompletionPercent { get; set; }

    public int KeyPasses { get; set; }
    public int FoulsCommitted { get; set; }
    public int FoulsSuffered { get; set; }
    public int TacklesAttempted { get; set; }
    public int TacklesCompleted { get; set; }
    public int Interceptions { get; set; }
    public int PossessionWon { get; set; }
    public int PossessionLost { get; set; }
    public int Corners { get; set; }
    public int Saves { get; set; }

    /// <summary>Kilometres run, as the game counts them.</summary>
    public double DistanceKm { get; set; }
}
