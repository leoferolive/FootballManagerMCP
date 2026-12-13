namespace FootballManager.Domain.Status;

/// <summary>
/// What the plugin answered, before it's judged: each read stands alone, so one the game didn't answer is null (or
/// listed in <see cref="Unanswered"/>) and the others still count.
/// </summary>
public class GameReadings
{
    public PluginStatus Plugin { get; set; } = new() { Reachable = false };
    public GameInfo? Game { get; set; }
    public SaveStatus? Save { get; set; }

    /// <summary>The plugin's own caveat about the save session (e.g. an investigation save is loaded).</summary>
    public string? SaveWarning { get; set; }

    /// <summary>Set when the game's current team isn't the user's: the career wasn't reported.</summary>
    public string? TeamWarning { get; set; }

    public DateOnly? Date { get; set; }
    public string? Team { get; set; }

    /// <summary>The date of the user's next fixture; null when there is none or the game didn't say.</summary>
    public DateOnly? NextMatchDate { get; set; }
    public string? ContinueState { get; set; }
    public bool? LiveMatch { get; set; }
    public string? MatchPeriod { get; set; }
    public string? MatchTime { get; set; }

    /// <summary>
    /// The plugin's own verdict on whether a change would go through now (its /write-check, the rule its write guard
    /// applies); null when it didn't answer, e.g. a plugin too old to have the endpoint.
    /// </summary>
    public WriteStatus? WriteCheck { get; set; }

    /// <summary>The reads that failed or timed out, e.g. "the game date".</summary>
    public List<string> Unanswered { get; set; } = [];
}
