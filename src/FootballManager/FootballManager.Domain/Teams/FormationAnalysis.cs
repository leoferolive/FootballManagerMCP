namespace FootballManager.Domain.Teams;

/// <summary>
/// A team's formation analysis, as the game's Data Hub shows it for the current season: the shapes it used, and the
/// shapes its opponents used against it, each split into in and out of possession. The shapes the team's matches show
/// (get_team) come from its lineups; this one adds minutes, starts and chances.
/// </summary>
public class FormationAnalysis
{
    public FormationPhases Used { get; set; } = new();
    public FormationPhases Faced { get; set; } = new();
}
