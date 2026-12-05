namespace FootballManager.Api.Responses.Tactics;

public class SlotPositionResponse
{
    public int Index { get; set; }

    /// <summary>The game's label: position and role abbreviations in its display language, e.g. "MOD (AI)".</summary>
    public string? InPossession { get; set; }

    /// <summary>
    /// The position as FM's English code with L/R for the side of a central line (DCL, MCR, WBL), whatever the game's
    /// language. Null when the label can't be told apart (a position the active tactic gives no clue to); inPossession
    /// then still holds the game's text.
    /// </summary>
    public string? Position { get; set; }

    public int? PlayerId { get; set; }
    public string? PlayerName { get; set; }

    /// <summary>The player's tactical effectiveness there, 0-100.</summary>
    public string? Effectiveness { get; set; }
}
