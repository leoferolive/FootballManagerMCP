using System.Text.Json.Serialization;

namespace FootballManager.Infrastructure.Dtos.Status;

// The plugin's /write-check: the verdict of the rule its write guard applies, plus what it read to decide.
internal sealed class BridgeWriteCheckDto
{
    [JsonPropertyName("allowed")]
    public bool? Allowed { get; set; }

    [JsonPropertyName("reason")]
    public string? Reason { get; set; }

    [JsonPropertyName("date")]
    public string? Date { get; set; }
}
