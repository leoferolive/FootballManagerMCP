namespace FootballManager.Domain.Status;

/// <summary>The running game, as the plugin reports it.</summary>
public class GameInfo
{
    /// <summary>"Football Manager 27".</summary>
    public string? Product { get; set; }

    /// <summary>The build, "27.1.1.2511875".</summary>
    public string? Version { get; set; }

    /// <summary>"6000.3.18f1-custom".</summary>
    public string? Unity { get; set; }

    /// <summary>Whether the game window has the focus.</summary>
    public bool? Focused { get; set; }
}
