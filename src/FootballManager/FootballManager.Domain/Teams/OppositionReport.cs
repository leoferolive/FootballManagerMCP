namespace FootballManager.Domain.Teams;

/// <summary>
/// A team's opposition report overview and team news. Strengths and weaknesses come from the user's scouting: they are
/// empty for a team the user's scouts haven't reported on.
/// </summary>
public class OppositionReport
{
    public int TeamId { get; set; }
    public string TeamName { get; set; } = string.Empty;

    /// <summary>The staff member who wrote the report.</summary>
    public string? Scout { get; set; }

    /// <summary>The game's view of the next meeting with the user's team, in its words (its language).</summary>
    public string? Assessment { get; set; }

    public ReportPlayer? KeyPlayer { get; set; }
    public List<ReportNote> Strengths { get; set; } = [];
    public List<ReportNote> Weaknesses { get; set; } = [];
    public List<InjuredPlayer> Injuries { get; set; } = [];

    /// <summary>The game's line on who is due back before the next fixture, in its words.</summary>
    public string? ReturnsNote { get; set; }

    public List<BannedPlayer> Suspensions { get; set; } = [];

    /// <summary>What is missing or uncertain, to pass on to the user.</summary>
    public List<string> Warnings { get; set; } = [];
}
