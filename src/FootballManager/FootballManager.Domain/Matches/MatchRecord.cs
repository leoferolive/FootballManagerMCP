namespace FootballManager.Domain.Matches;

/// <summary>Results and goals over a set of played matches, with the chances behind them (xG).</summary>
public class MatchRecord
{
    public int Played { get; set; }
    public int Won { get; set; }
    public int Drawn { get; set; }
    public int Lost { get; set; }
    public int GoalsFor { get; set; }
    public int GoalsAgainst { get; set; }

    /// <summary>
    /// The chances created and conceded, over the played matches the game kept xG for; null when it kept none (0 is a
    /// real value, so a missing one is never summed as 0).
    /// </summary>
    public double? ExpectedGoalsFor { get; set; }
    public double? ExpectedGoalsAgainst { get; set; }

    /// <summary>
    /// How many played matches the xG sums cover: those with xG for both sides (both are summed over the same matches).
    /// Less than Played when the game sent no xG for some.
    /// </summary>
    public int MatchesWithExpectedGoals { get; set; }

    public static MatchRecord Of(IEnumerable<MatchSummary> matches)
    {
        var played = matches.Where(m => m.Outcome is not null).ToList();
        var withXg = played.Where(m => m.Us.ExpectedGoals is not null && m.Them.ExpectedGoals is not null).ToList();

        return new MatchRecord
        {
            Played = played.Count,
            Won = played.Count(m => m.Outcome == MatchOutcome.Win),
            Drawn = played.Count(m => m.Outcome == MatchOutcome.Draw),
            Lost = played.Count(m => m.Outcome == MatchOutcome.Loss),
            GoalsFor = played.Sum(m => m.Us.Goals ?? 0),
            GoalsAgainst = played.Sum(m => m.Them.Goals ?? 0),
            ExpectedGoalsFor = withXg.Count == 0 ? null : withXg.Sum(m => m.Us.ExpectedGoals!.Value),
            ExpectedGoalsAgainst = withXg.Count == 0 ? null : withXg.Sum(m => m.Them.ExpectedGoals!.Value),
            MatchesWithExpectedGoals = withXg.Count
        };
    }

}
