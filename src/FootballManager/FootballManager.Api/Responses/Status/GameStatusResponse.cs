namespace FootballManager.Api.Responses.Status;

public class GameStatusResponse
{
    public ApiInfoResponse Api { get; set; } = new();
    public PluginStatusResponse Plugin { get; set; } = new();
    public GameInfoResponse? Game { get; set; }
    public SaveStatusResponse? Save { get; set; }

    /// <summary>Only with a save loaded.</summary>
    public CareerStatusResponse? Career { get; set; }

    /// <summary>Only with a save loaded.</summary>
    public FlowStatusResponse? Flow { get; set; }

    public WriteStatusResponse Writes { get; set; } = new();
    public CompatibilityResponse? Compatibility { get; set; }

    /// <summary>Which game this was read from and whether two are connected. Only with several game targets.</summary>
    public TargetInfoResponse? Target { get; set; }

    /// <summary>What to tell the user: a closed game, no save, an untested version.</summary>
    public List<string> Warnings { get; set; } = [];
}
