namespace FootballManager.Api.Responses.Status;

public class PluginStatusResponse
{
    /// <summary>False when the game is closed or the plugin doesn't answer; everything else is then left out. Null when the game wasn't asked (another request was using it).</summary>
    public bool? Reachable { get; set; }

    /// <summary>"MCPFM Bridge".</summary>
    public string? Name { get; set; }

    /// <summary>"0.13.1".</summary>
    public string? Version { get; set; }
}
