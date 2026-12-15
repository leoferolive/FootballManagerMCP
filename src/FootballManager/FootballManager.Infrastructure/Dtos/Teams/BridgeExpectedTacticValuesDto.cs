using System.Text.Json.Serialization;
using FootballManager.Infrastructure.Constants;

namespace FootballManager.Infrastructure.Dtos.Teams;

/// <summary>A team's expected line-up for one phase, as the opposition report reads it.</summary>
internal sealed class BridgeExpectedTacticValuesDto
{
    [JsonPropertyName(PreparationConstants.ExpectedTactic)]
    public BridgeExpectedTacticDto? Tactic { get; set; }
}
