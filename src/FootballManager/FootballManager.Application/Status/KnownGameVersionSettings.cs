namespace FootballManager.Application.Status;

/// <summary>
/// One entry of the "KnownGameVersions" section of appsettings.json: a game build the user has tried MCPFM on. The
/// fields are nullable so a missing one is reported by validation instead of silently becoming a default.
/// </summary>
public class KnownGameVersionSettings
{
    /// <summary>The build, as get_game_status reports it (for example "27.1.1.2511875").</summary>
    public string? Version { get; set; }

    public bool ReadsTested { get; set; }

    public bool WritesTested { get; set; }

    /// <summary>Optional; shown in the compatibility note.</summary>
    public string? Note { get; set; }
}
