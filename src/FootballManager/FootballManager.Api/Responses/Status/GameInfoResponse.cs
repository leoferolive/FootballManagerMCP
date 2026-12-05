namespace FootballManager.Api.Responses.Status;

public class GameInfoResponse
{
    /// <summary>"Football Manager 27".</summary>
    public string? Product { get; set; }

    /// <summary>The build, "27.1.1.2511875".</summary>
    public string? Version { get; set; }

    public string? Unity { get; set; }
    public bool? Focused { get; set; }
}
