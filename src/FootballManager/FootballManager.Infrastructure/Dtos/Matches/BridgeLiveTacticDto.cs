using System.Text.Json.Serialization;
using FootballManager.Infrastructure.Constants;

namespace FootballManager.Infrastructure.Dtos.Matches;

/// <summary>The match's own tactic, as a whole.</summary>
internal sealed class BridgeLiveTacticDto
{
    [JsonPropertyName(TacticConstants.MentalityValue)]
    public long? MentalityId { get; set; }

    [JsonPropertyName(TacticConstants.Mentality)]
    public string? MentalityName { get; set; }

    [JsonPropertyName(LiveMatchConstants.TacticName)]
    public string? Name { get; set; }

    [JsonPropertyName(LiveMatchConstants.SubsRemaining)]
    public int? SubsRemaining { get; set; }

    [JsonPropertyName(LiveMatchConstants.StoppagesRemaining)]
    public int? StoppagesRemaining { get; set; }
}

/// <summary>One slot of the match's tactic in one phase: the player there, his position mask and his role mask.</summary>
internal sealed class BridgeLiveLineupSlotDto
{
    [JsonPropertyName(TacticConstants.LineupPlayerName)]
    public string? PlayerName { get; set; }

    [JsonPropertyName(TacticConstants.PositionValue)]
    public ulong? Position { get; set; }

    [JsonPropertyName(TacticConstants.RoleValue)]
    public ulong? Role { get; set; }
}
