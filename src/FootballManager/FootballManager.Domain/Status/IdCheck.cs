namespace FootballManager.Domain.Status;

public enum IdState
{
    /// <summary>The game has the name, and (where a number was expected) its number is the one MCPFM holds.</summary>
    Ok,

    /// <summary>The game has the name under another number: the game's is used, and a warning is logged.</summary>
    Different,

    /// <summary>The game doesn't have the name: the number MCPFM holds is used, unverified.</summary>
    NotFound,

    /// <summary>The game couldn't be asked (closed, or a plugin without the endpoint): the held number is used.</summary>
    NotChecked,

    /// <summary>The game has no name for it (a native id, a count): it can only be checked by hand on each patch.</summary>
    Unverifiable
}

/// <summary>One id MCPFM sends to the game, checked against the game's own names.</summary>
public class IdCheck
{
    public string Name { get; set; } = string.Empty;

    /// <summary>What the id is: an action id, an event id, an event name, a field id, a property name, a constant.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>The number MCPFM holds; null for a name checked only for existing.</summary>
    public long? Expected { get; set; }

    /// <summary>The number the game has for the name.</summary>
    public long? Resolved { get; set; }

    public IdState State { get; set; }

    /// <summary>A change to the game depends on it.</summary>
    public bool UsedByWrites { get; set; }

    public string? Note { get; set; }
}

public class IdReport
{
    /// <summary>"ok", "divergent" (the game renumbered something) or "unverified" (something couldn't be checked).</summary>
    public string Summary { get; set; } = string.Empty;

    public List<IdCheck> Checks { get; set; } = [];

    public static string SummaryOf(IEnumerable<IdCheck> checks)
    {
        var states = checks.Select(check => check.State).ToList();

        return states.Contains(IdState.Different) ? "divergent"
            : states.Any(state => state is IdState.NotFound or IdState.NotChecked) ? "unverified"
            : "ok";
    }
}

/// <summary>What <c>GET /compatibility</c> answers: the version, and each id.</summary>
public class CompatibilityReport
{
    public GameInfo? Game { get; set; }
    public string? PluginVersion { get; set; }
    public CompatibilityStatus? Compatibility { get; set; }
    public List<KnownVersionInfo> TestedVersions { get; set; } = [];

    /// <summary>Null when the plugin couldn't be asked.</summary>
    public IdReport? Ids { get; set; }

    public List<string> Warnings { get; set; } = [];
}

public class KnownVersionInfo
{
    public string Version { get; set; } = string.Empty;
    public bool ReadsTested { get; set; }
    public bool WritesTested { get; set; }
    public string Note { get; set; } = string.Empty;
}
