namespace FootballManager.Domain.Teams;

/// <summary>One strength or weakness of a team's report, in the game's words (its language).</summary>
public class ReportNote
{
    public string Topic { get; set; } = string.Empty;
    public string Detail { get; set; } = string.Empty;
}
