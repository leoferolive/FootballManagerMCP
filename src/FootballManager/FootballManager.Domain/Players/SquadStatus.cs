namespace FootballManager.Domain.Players;

/// <summary>
/// A player's squad status, in the game's display language: the playing time his contract agrees ("Key player", "Rotation
/// player"), the one agreed for a later season, the one he is getting, and how the two compare. A part the game doesn't set is null.
/// </summary>
public class SquadStatus
{
    /// <summary>The playing time his contract agrees.</summary>
    public string? Agreed { get; set; }

    /// <summary>The playing time agreed for a later season, when the contract sets one.</summary>
    public string? Future { get; set; }

    /// <summary>The playing time he is getting, on the same scale.</summary>
    public string? Actual { get; set; }

    /// <summary>The game's verdict on the two, e.g. "Matches promised playing time".</summary>
    public string? ComparedWithAgreed { get; set; }
}
