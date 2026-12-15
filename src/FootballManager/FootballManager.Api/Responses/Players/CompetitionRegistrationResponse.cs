namespace FootballManager.Api.Responses.Players;

/// <summary>Squad registration window and player counts for a competition the club enters.</summary>
public class CompetitionRegistrationResponse
{
    public int CompetitionId { get; set; }
    public required string Competition { get; set; }
    public bool? IsWindowOpen { get; set; }
    public string? WindowStatus { get; set; }
    public string? DeadlineDate { get; set; }
    public int? MaxSquadSize { get; set; }
    public int? RegisteredCount { get; set; }
    public int? UnregisteredCount { get; set; }
    public bool? MeetsRules { get; set; }

    /// <summary>Only sent when true: this is the competition of the club's next match.</summary>
    public bool? IsNextMatchCompetition { get; set; }
}
