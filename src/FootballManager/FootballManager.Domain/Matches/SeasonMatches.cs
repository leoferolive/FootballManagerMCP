namespace FootballManager.Domain.Matches;

/// <summary>The user's season so far: the matches played, the next ones, and the record over competitive matches.</summary>
public class SeasonMatches
{
    public required string TeamName { get; set; }

    /// <summary>Competitive matches only; friendlies never count.</summary>
    public required MatchRecord Overall { get; set; }
    public required MatchRecord Home { get; set; }
    public required MatchRecord Away { get; set; }

    /// <summary>
    /// The record over the competitive matches among <see cref="Played"/> once a filter (last, competition, from, to)
    /// narrowed them; null when none did, as then it is <see cref="Overall"/>.
    /// </summary>
    public MatchRecord? FilteredRecord { get; set; }

    public List<MatchSummary> Played { get; set; } = [];
    public List<MatchSummary> Upcoming { get; set; } = [];

    /// <summary>Fixtures the game didn't send in full, or matches without xG: the record may be short of them.</summary>
    public List<string> Warnings { get; set; } = [];
}
