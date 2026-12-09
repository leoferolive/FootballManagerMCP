namespace FootballManager.Domain.Status;

/// <summary>Whether a save is open in the game.</summary>
public class SaveStatus
{
    public bool Loaded { get; set; }

    /// <summary>The game is still loading a save: nothing in it can be read yet.</summary>
    public bool Loading { get; set; }

    /// <summary>The open save's name, e.g. "Real Vilanova - FM27".</summary>
    public string? Name { get; set; }

    /// <summary>The save is the plugin's own investigation save, not the user's career.</summary>
    public bool IsInvestigationSave { get; set; }
}
