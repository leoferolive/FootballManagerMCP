namespace FootballManager.Domain.Status;

/// <summary>What has been verified on the running game's version.</summary>
public class CompatibilityStatus
{
    /// <summary>The version is one MCPFM has been tried on (see KnownGameVersions).</summary>
    public bool GameVersionKnown { get; set; }

    public bool ReadsTested { get; set; }
    public bool WritesTested { get; set; }

    /// <summary>
    /// How the ids MCPFM sends match the game's own names: "ok", "divergent" or "unverified" (see IdReport). Left out when
    /// the game couldn't be asked. The details are in GET /compatibility.
    /// </summary>
    public string? Ids { get; set; }

    /// <summary>The ids that aren't "ok" (without the ones that have no name to check), as "name: state".</summary>
    public List<string>? IdProblems { get; set; }

    public string Note { get; set; } = string.Empty;
}
