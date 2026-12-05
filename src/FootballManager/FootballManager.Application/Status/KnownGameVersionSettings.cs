namespace FootballManager.Application.Status;

/// <summary>One entry of the "KnownGameVersions" section of appsettings.json: a game build the user has tried MCPFM on.</summary>
public class KnownGameVersionSettings
{
    /// <summary>
    /// The build, as get_game_status reports it (for example "27.1.1.2511875"). Nullable so a missing one is
    /// reported; a missing flag, on the other hand, means not tested.
    /// </summary>
    public string? Version { get; set; }

    public bool ReadsTested { get; set; }

    public bool WritesTested { get; set; }

    /// <summary>Optional; shown in the compatibility note.</summary>
    public string? Note { get; set; }
}
