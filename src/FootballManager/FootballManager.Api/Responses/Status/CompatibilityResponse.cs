namespace FootballManager.Api.Responses.Status;

public class CompatibilityResponse
{
    public bool GameVersionKnown { get; set; }
    public bool ReadsTested { get; set; }

    /// <summary>False means: warn the user before applying any change.</summary>
    public bool WritesTested { get; set; }

    /// <summary>"ok", "divergent" (the game renumbered an id MCPFM sends) or "unverified"; left out if it couldn't be checked.</summary>
    public string? Ids { get; set; }

    /// <summary>Which ids aren't ok, as "name: state"; GET /api/v1/compatibility has the details.</summary>
    public List<string>? IdProblems { get; set; }

    public string Note { get; set; } = string.Empty;
}
