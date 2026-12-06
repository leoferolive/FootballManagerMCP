using FootballManager.Api.Responses.Common;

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

    /// <summary>
    /// True when position was read off the label (every slot but the active one), not given by the game: check it
    /// against the formation's name. Left out when the code is exact or absent.
    /// </summary>
    public bool? PositionInferred { get; set; }

    public int? PlayerId { get; set; }
    public string? PlayerName { get; set; }

    /// <summary>The player's tactical effectiveness there, 0-100.</summary>
    public RatingResponse? Effectiveness { get; set; }
}
