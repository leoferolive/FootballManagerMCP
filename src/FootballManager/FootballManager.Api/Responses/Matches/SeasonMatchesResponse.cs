namespace FootballManager.Api.Responses.Matches;

public class SeasonMatchesResponse
{
    public required string TeamName { get; set; }

    /// <summary>Competitive matches only.</summary>
    public required MatchRecordResponse Overall { get; set; }
    public required MatchRecordResponse Home { get; set; }
    public required MatchRecordResponse Away { get; set; }

    /// <summary>The record over the competitive matches in Played once a filter narrowed them; the three above stay the whole season's.</summary>
    public MatchRecordResponse? FilteredRecord { get; set; }

    public List<MatchSummaryResponse> Played { get; set; } = [];
    public List<MatchSummaryResponse> Upcoming { get; set; } = [];

    public List<string>? Warnings { get; set; }
}
