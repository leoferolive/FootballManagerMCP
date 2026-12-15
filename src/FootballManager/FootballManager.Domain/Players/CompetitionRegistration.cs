namespace FootballManager.Domain.Players;

/// <summary>Squad registration window and counts for one competition the club enters.</summary>
public class CompetitionRegistration
{
    public int CompetitionId { get; set; }
    public required string Competition { get; set; }
    public bool? IsWindowOpen { get; set; }

    /// <summary>The game's window countdown text, in the display language.</summary>
    public string? WindowStatus { get; set; }

    /// <summary>yyyy-MM-dd; null when blank or not set.</summary>
    public string? DeadlineDate { get; set; }

    public int? MaxSquadSize { get; set; }
    public int? RegisteredCount { get; set; }
    public int? UnregisteredCount { get; set; }
    public bool? MeetsRules { get; set; }

    /// <summary>True when this is the competition of the club's next match.</summary>
    public bool IsNextMatchCompetition { get; set; }
}
