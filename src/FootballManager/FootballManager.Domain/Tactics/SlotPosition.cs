namespace FootballManager.Domain.Tactics;

/// <summary>One position of a saved tactic, with the player the game puts there and how effective they'd be.</summary>
public class SlotPosition
{
    public int Index { get; set; }

    /// <summary>The game's own label: its position and role abbreviations in its display language, e.g. "MOD (AI)".</summary>
    public string? InPossession { get; set; }

    /// <summary>
    /// The position as FM's English code, whatever the game's language. Exact for the active slot; for the others it's
    /// read off the label (see SlotLabelDecoder), so null when the label can't be told.
    /// </summary>
    public TacticalPosition? Position { get; set; }

    public int? PlayerId { get; set; }
    public string? PlayerName { get; set; }
    public Rating? Effectiveness { get; set; }
}
