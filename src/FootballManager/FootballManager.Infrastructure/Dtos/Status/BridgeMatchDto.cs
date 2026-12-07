using System.Text.Json.Serialization;
using FootballManager.Infrastructure.Constants;

namespace FootballManager.Infrastructure.Dtos.Status;

internal sealed class BridgeMatchDto
{
    [JsonPropertyName(StatusConstants.MatchPeriod)]
    public string? Period { get; set; }

    [JsonPropertyName(StatusConstants.MatchTime)]
    public string? Time { get; set; }
}
