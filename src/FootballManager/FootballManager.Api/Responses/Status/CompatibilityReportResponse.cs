using FootballManager.Domain.Status;

namespace FootballManager.Api.Responses.Status;

public class CompatibilityReportResponse
{
    public GameInfoResponse? Game { get; set; }
    public string? PluginVersion { get; set; }
    public CompatibilityResponse? Compatibility { get; set; }
    public List<KnownVersionResponse> TestedVersions { get; set; } = [];

    /// <summary>Left out when the plugin couldn't be asked.</summary>
    public IdReportResponse? Ids { get; set; }

    public List<string> Warnings { get; set; } = [];
}

public class KnownVersionResponse
{
    public string Version { get; set; } = string.Empty;
    public bool ReadsTested { get; set; }
    public bool WritesTested { get; set; }
    public string Note { get; set; } = string.Empty;
}

public class IdReportResponse
{
    /// <summary>"ok", "divergent" (the game renumbered something) or "unverified" (something couldn't be checked).</summary>
    public string Summary { get; set; } = string.Empty;

    public List<IdCheckResponse> Checks { get; set; } = [];
}

public class IdCheckResponse
{
    public string Name { get; set; } = string.Empty;

    /// <summary>actionId, eventId, eventName, fieldId, propertyName or constant.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>The number the code holds; left out for a name checked only for existing.</summary>
    public long? Expected { get; set; }

    /// <summary>The number the game has for the name.</summary>
    public long? Resolved { get; set; }

    /// <summary>Ok, Different (the game's number is used), NotFound and NotChecked (the code's number is used, unverified), or Unverifiable.</summary>
    public IdState State { get; set; }

    /// <summary>A change to the game depends on it.</summary>
    public bool UsedByWrites { get; set; }

    public string? Note { get; set; }
}
