namespace FootballManager.Domain.Status;

/// <summary>
/// Where the game and the bridge stand, put together from independent reads. Whatever couldn't be read is null, with
/// the reason in <see cref="Warnings"/>.
/// </summary>
public class GameStatus
{
    public PluginStatus Plugin { get; set; } = new();
    public GameInfo? Game { get; set; }
    public SaveStatus? Save { get; set; }

    /// <summary>Only with a save loaded.</summary>
    public CareerStatus? Career { get; set; }

    /// <summary>Only with a save loaded.</summary>
    public FlowStatus? Flow { get; set; }

    public WriteStatus Writes { get; set; } = new();
    public CompatibilityStatus? Compatibility { get; set; }

    /// <summary>Which game this status was read from, and the state of the "one game connected at a time" rule. Only with several targets.</summary>
    public Targets.TargetInfo? Target { get; set; }
    public List<string> Warnings { get; set; } = [];
}
