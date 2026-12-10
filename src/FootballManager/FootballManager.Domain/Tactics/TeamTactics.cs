using FootballManager.Domain.Tactics.Editing;

namespace FootballManager.Domain.Tactics;

/// <summary>The user's tactics, read live from the running game: the three slots, and the active one in full.</summary>
public class TeamTactics
{
    public required string TeamName { get; set; }
    public List<TacticSlot> Slots { get; set; } = [];

    /// <summary>The active tactic in full; null when a slot other than the active one was asked for.</summary>
    public ActiveTactic? Active { get; set; }

    /// <summary>The tactical styles the game recommends for this squad, best first: the key set_tactic takes and the game's label.</summary>
    public List<TacticOption> RecommendedStyles { get; set; } = [];

    /// <summary>Captains, and who is responsible for set pieces; only when asked for (includeSetPieces).</summary>
    public SetPieces? SetPieces { get; set; }

    /// <summary>What the game didn't send, e.g. "effectiveness unavailable"; the rest of the answer is still good.</summary>
    public List<string> Warnings { get; set; } = [];
}
