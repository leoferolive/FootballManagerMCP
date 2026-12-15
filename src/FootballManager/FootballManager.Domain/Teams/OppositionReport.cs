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

    /// <summary>Only when asked for (see <see cref="OppositionSections"/>): the line-up the game expects.</summary>
    public ExpectedLineup? ExpectedLineup { get; set; }

    /// <summary>Only when asked for: the expected tactical style and the manager's profile.</summary>
    public ExpectedTactics? ExpectedTactics { get; set; }

    /// <summary>Only when asked for: the shapes the team used and faced, from the Data Hub.</summary>
    public FormationAnalysis? Formations { get; set; }

    /// <summary>Only when asked for: how the team scores and concedes, and its set-piece notes.</summary>
    public GoalAnalysis? GoalAnalysis { get; set; }

    /// <summary>What is missing or uncertain, to pass on to the user.</summary>
    public List<string> Warnings { get; set; } = [];
}
