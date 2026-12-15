namespace FootballManager.Api.Responses.Targets;

/// <summary>One game the API can reach. Never carries the bridge's token.</summary>
public class TargetResponse
{
    public string Name { get; set; } = string.Empty;

    /// <summary>The plugin answered.</summary>
    public bool Reachable { get; set; }

    /// <summary>The last probe got no answer in time (the game busy, or unreachable); a connected game stays so for a while.</summary>
    public bool Busy { get; set; }

    public bool SaveLoaded { get; set; }
    public string? SaveName { get; set; }
    public string? GameVersion { get; set; }

    /// <summary>The one connected game (plugin answering and a save loaded): requests go here.</summary>
    public bool Active { get; set; }

    /// <summary>Connected together with another game: nothing is written until one is closed.</summary>
    public bool Conflict { get; set; }
}

public class TargetsResponse
{
    public List<TargetResponse> Targets { get; set; } = [];

    /// <summary>The name of the one connected target; null with none or with a conflict.</summary>
    public string? Active { get; set; }

    public bool Conflict { get; set; }

    /// <summary>The conflicting games hold a save of the same name: syncing it from both devices corrupts it.</summary>
    public bool SameSave { get; set; }

    /// <summary>What to tell the user (the conflict, with the Syncthing risk when it is the same save).</summary>
    public string? Warning { get; set; }
}
