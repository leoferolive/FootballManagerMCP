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

    /// <summary>Played matches without xG for one side or both (not in the xG sums above).</summary>
    public int WithoutExpectedGoals { get; set; }

    public static MatchRecord Of(IEnumerable<MatchSummary> matches)
    {
        var played = matches.Where(m => m.Outcome is not null).ToList();

        return new MatchRecord
        {
            Played = played.Count,
            Won = played.Count(m => m.Outcome == MatchOutcome.Win),
            Drawn = played.Count(m => m.Outcome == MatchOutcome.Draw),
            Lost = played.Count(m => m.Outcome == MatchOutcome.Loss),
            GoalsFor = played.Sum(m => m.Us.Goals ?? 0),
            GoalsAgainst = played.Sum(m => m.Them.Goals ?? 0),
            ExpectedGoalsFor = SumOrNull(played.Select(m => m.Us.ExpectedGoals)),
            ExpectedGoalsAgainst = SumOrNull(played.Select(m => m.Them.ExpectedGoals)),
            WithoutExpectedGoals = played.Count(m => m.Us.ExpectedGoals is null || m.Them.ExpectedGoals is null)
        };
    }

    private static double? SumOrNull(IEnumerable<double?> values)
    {
        var known = values.OfType<double>().ToList();
        return known.Count == 0 ? null : known.Sum();
    }
}
