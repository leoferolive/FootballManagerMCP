using System.Text.Json;
using System.Text.Json.Serialization;
using FootballManager.Infrastructure.Constants;

namespace FootballManager.Infrastructure.Dtos.Tactics;

/// <summary>One lineup slot of the active tactic in one phase (in or out of possession).</summary>
internal sealed class BridgeLineupSlotDto
{
    /// <summary>
    /// The slot's player record itself, read only to tell an empty slot: the game answers it as null (or its null
    /// reference) for an empty slot, while the player's own properties then run through an empty record and are never
    /// answered (pending). Undefined when not in the answer (not asked, or not answered).
    /// </summary>
    [JsonPropertyName(TacticConstants.LineupPlayer)]
    public JsonElement Player { get; set; }

    [JsonPropertyName(TacticConstants.LineupPlayerId)]
    public int? PlayerId { get; set; }

    [JsonPropertyName(TacticConstants.LineupPlayerName)]
    public string? PlayerName { get; set; }

    /// <summary>A position mask (see PositionMasks).</summary>
    [JsonPropertyName(TacticConstants.PositionValue)]
    public ulong? Position { get; set; }

    /// <summary>A role mask: one bit per role, numbered separately in and out of possession.</summary>
    [JsonPropertyName(TacticConstants.RoleValue)]
    public ulong? Role { get; set; }

    [JsonPropertyName(TacticConstants.LineupRoleRating)]
    public BridgeRatingDto? Rating { get; set; }
}
