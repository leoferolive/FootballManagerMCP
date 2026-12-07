namespace FootballManager.Api.Responses.Status;

public class FlowStatusResponse
{
    /// <summary>The Continue button's state, e.g. "CanContinue" or "Processing".</summary>
    public string? ContinueState { get; set; }

    /// <summary>A match of the user's team is being played; left out when the game didn't say.</summary>
    public bool? LiveMatch { get; set; }

    /// <summary>The match's period (FirstHalf, HalfTime, SecondHalf...) while it is live; left out otherwise.</summary>
    public string? MatchPeriod { get; set; }

    /// <summary>The match clock (e.g. "25:27") while it is live; left out otherwise.</summary>
    public string? MatchTime { get; set; }
}
