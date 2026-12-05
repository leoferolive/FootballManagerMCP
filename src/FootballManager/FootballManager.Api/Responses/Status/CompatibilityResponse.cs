namespace FootballManager.Api.Responses.Status;

public class CompatibilityResponse
{
    public bool GameVersionKnown { get; set; }
    public bool ReadsTested { get; set; }

    /// <summary>False means: warn the user before applying any change.</summary>
    public bool WritesTested { get; set; }

    public string Note { get; set; } = string.Empty;
}
