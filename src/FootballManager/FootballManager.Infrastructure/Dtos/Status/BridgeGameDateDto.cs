using System.Text.Json.Serialization;
using FootballManager.Infrastructure.Constants;

namespace FootballManager.Infrastructure.Dtos.Status;

internal sealed class BridgeGameDateDto
{
    [JsonPropertyName(StatusConstants.GameDate)]
    public string? Date { get; set; }
}
