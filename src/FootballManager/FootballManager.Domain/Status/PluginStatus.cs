namespace FootballManager.Domain.Status;

/// <summary>The MCPFM plugin inside the game: whether it answers, and which build it is.</summary>
public class PluginStatus
{
    /// <summary>Null when it wasn't tried: the status answered without reading the game (it was busy).</summary>
    public bool? Reachable { get; set; }

    /// <summary>"MCPFM Bridge".</summary>
    public string? Name { get; set; }

    /// <summary>"0.13.1".</summary>
    public string? Version { get; set; }
}
