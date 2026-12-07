namespace FootballManager.Domain.Status;

/// <summary>What the game is doing: whether Continue is pressable, whether the user's team is playing.</summary>
public class FlowStatus
{
    /// <summary>The Continue button's state in the game's own words, e.g. "CanContinue" or "Processing".</summary>
    public string? ContinueState { get; set; }

    /// <summary>A match of the user's team is being played now; null when the game didn't say.</summary>
    public bool? LiveMatch { get; set; }

    /// <summary>The match's period (e.g. "FirstHalf", "HalfTime", "SecondHalf") while it is live; null otherwise or when unread.</summary>
    public string? MatchPeriod { get; set; }

    /// <summary>The match clock (e.g. "25:27") while it is live; null otherwise or when unread.</summary>
    public string? MatchTime { get; set; }
}
