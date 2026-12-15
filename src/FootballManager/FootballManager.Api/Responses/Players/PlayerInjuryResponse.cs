namespace FootballManager.Api.Responses.Players;

/// <summary>A player's current injury as the game describes it, in its display language.</summary>
public class PlayerInjuryResponse
{
    public string? Description { get; set; }
    public string? Cause { get; set; }
    public string? ReceivedIn { get; set; }
    public string? Date { get; set; }
    public int? ReturnDays { get; set; }
    public string? Return { get; set; }

    /// <summary>The Medical Centre's advice on minutes for the next match.</summary>
    public string? NextMatchAdvice { get; set; }

    public bool? IsRecurring { get; set; }
}
