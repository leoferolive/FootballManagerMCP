namespace FootballManager.Domain.Players;

/// <summary>A player's current injury as the game describes it, in its display language.</summary>
public class PlayerInjury
{
    /// <summary>E.g. "A tight groin".</summary>
    public string? Description { get; set; }

    /// <summary>How it happened, e.g. "Injured turning sharply".</summary>
    public string? Cause { get; set; }

    /// <summary>Where it happened, e.g. "Received in a training incident".</summary>
    public string? ReceivedIn { get; set; }

    /// <summary>The game's text for the day it happened.</summary>
    public string? Date { get; set; }

    /// <summary>Days until the expected return.</summary>
    public int? ReturnDays { get; set; }

    /// <summary>The game's text for it, e.g. "Expected to return in 1 day".</summary>
    public string? Return { get; set; }

    /// <summary>The Medical Centre's advice on minutes for the next match.</summary>
    public string? NextMatchAdvice { get; set; }

    public bool? IsRecurring { get; set; }
}
