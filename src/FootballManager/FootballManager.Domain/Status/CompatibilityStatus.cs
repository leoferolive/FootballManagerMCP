namespace FootballManager.Domain.Status;

/// <summary>What has been verified on the running game's version.</summary>
public class CompatibilityStatus
{
    /// <summary>The version is one MCPFM has been tried on (see KnownGameVersions).</summary>
    public bool GameVersionKnown { get; set; }

    public bool ReadsTested { get; set; }
    public bool WritesTested { get; set; }

    public string Note { get; set; } = string.Empty;
}
