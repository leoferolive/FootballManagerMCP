using System.Text.Json.Serialization;
using FootballManager.Infrastructure.Constants;

namespace FootballManager.Infrastructure.Dtos.Status;

internal sealed class BridgeContinueDto
{
    [JsonPropertyName(StatusConstants.ContinueState)]
    public string? State { get; set; }
}
