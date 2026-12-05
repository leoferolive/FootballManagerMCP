namespace FootballManager.Infrastructure.Dtos.Status;

/// <summary>The plugin's /session answer.</summary>
internal sealed class BridgeSessionDto
{
    public bool Loaded { get; set; }
    public string? LoadedSave { get; set; }
    public bool IsInvestigationSave { get; set; }
    public bool Loading { get; set; }
    public string? Warning { get; set; }
}
