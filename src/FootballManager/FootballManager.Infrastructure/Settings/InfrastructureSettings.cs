namespace FootballManager.Infrastructure.Settings;

public class InfrastructureSettings
{
    /// <summary>
    /// The plugin's header with the password of a bridge that asks for one (the plugin's [Bridge] Token).
    /// </summary>
    public const string TokenHeader = "X-MCPFM-Token";

    /// <summary>The name of the single target when no Targets are configured.</summary>
    public const string DefaultTargetName = "default";

    /// <summary>Where the MCPFM plugin inside the game listens (its BepInEx config sets the port).</summary>
    public required string GameBridgeBaseUrl { get; set; }

    /// <summary>
    /// Host header to send instead of the URL's. The plugin only answers requests addressed to localhost, so a
    /// container reaching it as host.docker.internal sets "localhost:5121" here.
    /// </summary>
    public string? GameBridgeHostHeader { get; set; }

    /// <summary>
    /// The bridge's password (the plugin's [Bridge] Token), sent as X-MCPFM-Token to the single bridge above and to any
    /// target without its own Token. Unset sends none.
    /// </summary>
    public string? GameBridgeToken { get; set; }

    /// <summary>
    /// Several games the API can reach (the PC's and the Steam Deck's), only one connected at a time. Empty: the single
    /// bridge above is the one target, named "default", as before.
    /// </summary>
    public List<BridgeTargetSettings> Targets { get; set; } = [];

    public int TimeoutSeconds { get; set; } = 60;

    /// <summary>
    /// How long a probe of a target (its /status and /session) may take before the target counts as not answering. Both need
    /// the game's main thread, so a slow device (the Steam Deck under Proton) may need more; each target can set its own.
    /// </summary>
    public int ProbeTimeoutMs { get; set; } = 1500;
}

public class BridgeTargetSettings
{
    /// <summary>"pc", "deck": what requests and answers call the game.</summary>
    public string Name { get; set; } = string.Empty;

    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>Like InfrastructureSettings.GameBridgeHostHeader, for this target.</summary>
    public string? HostHeader { get; set; }

    /// <summary>The bridge's password, sent as X-MCPFM-Token; never shown in any answer.</summary>
    public string? Token { get; set; }

    /// <summary>Like InfrastructureSettings.ProbeTimeoutMs, for this target (e.g. more for the Steam Deck).</summary>
    public int? ProbeTimeoutMs { get; set; }
}
