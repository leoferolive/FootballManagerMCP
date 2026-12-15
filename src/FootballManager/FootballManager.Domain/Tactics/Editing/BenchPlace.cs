namespace FootballManager.Domain.Tactics.Editing;

/// <summary>A substitute's place in the matchday squad, and who holds it.</summary>
public class BenchPlace
{
    /// <summary>The game's team selection index: 11 for the bench's first place, one more for each next.</summary>
    public int Index { get; set; }

    /// <summary>Null for an empty place.</summary>
    public int? PlayerId { get; set; }

    public string? PlayerName { get; set; }

    /// <summary>Why a place that is held has no player name or id (e.g. a player outside the first-team squad); null otherwise.</summary>
    public string? Note { get; set; }
}
