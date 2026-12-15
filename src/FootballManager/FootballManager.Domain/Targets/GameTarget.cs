namespace FootballManager.Domain.Targets;

/// <summary>One game the API can reach (the PC's, the Steam Deck's), as the last probe of its plugin saw it. Never carries its token.</summary>
public class GameTarget
{
    public string Name { get; set; } = string.Empty;

    /// <summary>The plugin answered.</summary>
    public bool Reachable { get; set; }

    public bool SaveLoaded { get; set; }
    public string? SaveName { get; set; }
    public string? GameVersion { get; set; }

    /// <summary>The last probe got no answer in time: the game is open but busy (its main thread), or unreachable.</summary>
    public bool Busy { get; set; }

    /// <summary>The plugin answered and a save is loaded and ready: this game counts as connected.</summary>
    public bool Connected { get; set; }

    /// <summary>The one connected game, the one requests go to.</summary>
    public bool Active { get; set; }

    /// <summary>Connected together with another game: nothing is written until one is closed.</summary>
    public bool Conflict { get; set; }
}

/// <summary>Every target and what the rule "only one game connected at a time" makes of them.</summary>
public class TargetsOverview
{
    public List<GameTarget> Targets { get; set; } = [];

    /// <summary>The name of the one connected target; null with none or with a conflict.</summary>
    public string? Active { get; set; }

    public bool Conflict { get; set; }

    /// <summary>The conflicting games hold a save with the same name: syncing the same save from two devices corrupts it.</summary>
    public bool SameSave { get; set; }

    /// <summary>What to tell the user: the conflict, with the Syncthing risk when the save is the same.</summary>
    public string? Warning { get; set; }
}

/// <summary>Which target the status was read from, and the state of the rule.</summary>
public class TargetInfo
{
    /// <summary>The target this status was read from (the active one, or the one asked for).</summary>
    public string? Name { get; set; }

    /// <summary>The one connected target, null with none or with a conflict.</summary>
    public string? Active { get; set; }

    public bool Conflict { get; set; }
    public List<string> Connected { get; set; } = [];
}
