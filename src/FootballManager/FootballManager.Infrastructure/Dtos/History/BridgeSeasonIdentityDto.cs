using System.Text.Json.Serialization;
using FootballManager.Infrastructure.Constants;

namespace FootballManager.Infrastructure.Dtos.History;

/// <summary>Which season and club an entry is: what the two lists of a player's seasons are matched on.</summary>
internal sealed class BridgeSeasonIdentityDto
{
    [JsonPropertyName(HistoryConstants.Year)]
    public string? Year { get; set; }

    [JsonPropertyName(HistoryConstants.Club)]
    public string? Club { get; set; }
}
