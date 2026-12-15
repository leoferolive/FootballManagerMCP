namespace FootballManager.Domain.Players;

/// <summary>A player's current injury, with the game's texts as it words them (in the game's language).</summary>
public class PlayerInjury
{
    public string? Description { get; set; }

    /// <summary>How it happened.</summary>
    public string? Cause { get; set; }

    /// <summary>Where it happened.</summary>
    public string? ReceivedIn { get; set; }

    public string? Date { get; set; }

    /// <summary>Days until the expected return (the number to compare), and the game's text for it.</summary>
    public int? ReturnDays { get; set; }

    public string? Return { get; set; }

    /// <summary>The Medical Centre's advice on minutes for the next match.</summary>
    public string? NextMatchAdvice { get; set; }

    public bool? IsRecurring { get; set; }
}
