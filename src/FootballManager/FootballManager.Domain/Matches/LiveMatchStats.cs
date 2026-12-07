namespace FootballManager.Domain.Matches;

/// <summary>
/// A player's numbers in the match so far, or a team's: the game keeps no team totals while a match is live, so a team's are
/// the sums of its players' (those who left the pitch included).
/// </summary>
public class LiveMatchStats
{
    public int Shots { get; set; }
    public int ShotsOnTarget { get; set; }
    public double ExpectedGoals { get; set; }
    public int PassesAttempted { get; set; }
    public int PassesCompleted { get; set; }

    /// <summary>Null until a pass was attempted.</summary>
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
    public double DistanceKm { get; set; }
}
