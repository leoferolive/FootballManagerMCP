using System.Text.Json.Serialization;
using FootballManager.Infrastructure.Constants;

namespace FootballManager.Infrastructure.Dtos.Tactics;

/// <summary>The team's captains.</summary>
internal sealed class BridgeCaptainsDto
{
    [JsonPropertyName(TacticConstants.CaptainId)]
    public int? CaptainId { get; set; }

    [JsonPropertyName(TacticConstants.CaptainName)]
    public string? CaptainName { get; set; }

    [JsonPropertyName(TacticConstants.ViceCaptainId)]
    public int? ViceCaptainId { get; set; }

    [JsonPropertyName(TacticConstants.ViceCaptainName)]
    public string? ViceCaptainName { get; set; }
}
