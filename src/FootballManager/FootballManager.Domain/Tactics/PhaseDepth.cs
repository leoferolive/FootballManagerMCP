namespace FootballManager.Domain.Tactics;

/// <summary>The position, role and best-rated candidates for one lineup slot in one phase.</summary>
public class PhaseDepth
{
    /// <summary>The position as FM's English code; null when it can't be told (an inactive slot whose label can't be decoded).</summary>
    public TacticalPosition? Position { get; set; }

    /// <summary>The role's key, the game's English identifier (e.g. "CentreForward"), when known.</summary>
    public string? RoleKey { get; set; }

    public string? Role { get; set; }
    public string? RoleShortName { get; set; }

    /// <summary>False when the role couldn't be matched (an inactive slot's abbreviation that fits no role, or several): no candidates are listed then.</summary>
    public bool RoleKnown { get; set; }

    public List<DepthCandidate> Candidates { get; set; } = [];
}
