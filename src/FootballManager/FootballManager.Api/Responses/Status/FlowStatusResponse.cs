namespace FootballManager.Api.Responses.Status;

public class FlowStatusResponse
{
    /// <summary>The Continue button's state, e.g. "CanContinue" or "Processing".</summary>
    public string? ContinueState { get; set; }

    /// <summary>A match of the user's team is being played; left out when the game didn't say.</summary>
    public bool? LiveMatch { get; set; }
}
