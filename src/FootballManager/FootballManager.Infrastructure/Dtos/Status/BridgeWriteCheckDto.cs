using System.Text.Json.Serialization;

namespace FootballManager.Infrastructure.Dtos.Status;

// The plugin's /write-check: the verdict of the rule its write guard applies, plus what it read to decide.
internal sealed class BridgeWriteCheckDto
{
    [JsonPropertyName("allowed")]
    public bool? Allowed { get; set; }

    [JsonPropertyName("reason")]
    public string? Reason { get; set; }

    // The plugin's combined live-match answer (the game's IsDuringMatch or the next fixture's IsLiveMatch); absent from
    // a plugin built before this signal.
    [JsonPropertyName("liveMatch")]
    public bool? LiveMatch { get; set; }

    [JsonPropertyName("date")]
    public string? Date { get; set; }
}
