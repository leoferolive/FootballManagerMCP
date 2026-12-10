namespace FootballManager.Api.Responses.Matches;

public class MatchRecordResponse
{
    public int Played { get; set; }
    public int Won { get; set; }
    public int Drawn { get; set; }
    public int Lost { get; set; }
    public int GoalsFor { get; set; }
    public int GoalsAgainst { get; set; }

    /// <summary>Over the played matches the game kept xG for; absent when it kept none.</summary>
    public double? ExpectedGoalsFor { get; set; }
    public double? ExpectedGoalsAgainst { get; set; }

    /// <summary>How many of the played matches the xG sums cover (both sides' xG sent); less than played when the game sent none for some.</summary>
    public int MatchesWithExpectedGoals { get; set; }
}
