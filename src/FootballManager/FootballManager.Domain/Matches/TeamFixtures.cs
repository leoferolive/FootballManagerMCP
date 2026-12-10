namespace FootballManager.Domain.Matches;

/// <summary>Every fixture of the user's team this season, played and upcoming, in date order.</summary>
public class TeamFixtures
{
    public required string TeamName { get; set; }
    public List<MatchSummary> Fixtures { get; set; } = [];

    /// <summary>What the game left out or didn't send in full (fixtures without a date...), for the caller to see.</summary>
    public List<string> Warnings { get; set; } = [];
}
