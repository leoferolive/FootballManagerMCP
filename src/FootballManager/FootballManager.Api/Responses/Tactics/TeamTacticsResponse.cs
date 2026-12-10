using FootballManager.Api.Responses.Tactics.Editing;

namespace FootballManager.Api.Responses.Tactics;

public class TeamTacticsResponse
{
    public required string TeamName { get; set; }
    public List<TacticSlotResponse> Slots { get; set; } = [];
    /// <summary>The active tactic in full; left out when a slot other than the active one was asked for.</summary>
    public ActiveTacticResponse? Active { get; set; }
    /// <summary>The styles the game recommends, best first, each with the key set_tactic takes and the game's label.</summary>
    public List<TacticOptionResponse> RecommendedStyles { get; set; } = [];
    /// <summary>Captain, vice-captain, responsibility and takers; present only when includeSetPieces was asked for.</summary>
    public SetPiecesResponse? SetPieces { get; set; }
    /// <summary>What the game didn't send (e.g. "effectiveness unavailable": the slots then have no effectiveness); left out when empty.</summary>
    public List<string>? Warnings { get; set; }
}
