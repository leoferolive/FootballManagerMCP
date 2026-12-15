namespace FootballManager.Api.Responses.Fitness;

public class PlayerInjuryResponse
{
    public string? Description { get; set; }
    public string? Cause { get; set; }
    public string? ReceivedIn { get; set; }
    public string? Date { get; set; }

    /// <summary>Days until the expected return: the number to compare; <c>return</c> is the game's text for it.</summary>
    public int? ReturnDays { get; set; }

    public string? Return { get; set; }
    public string? NextMatchAdvice { get; set; }
    public bool? IsRecurring { get; set; }
}
