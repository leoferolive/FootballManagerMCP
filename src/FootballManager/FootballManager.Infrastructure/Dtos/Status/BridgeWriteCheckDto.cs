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

    // False when the live-match reads didn't finish (the game never answered IsDuringMatch in time, or liveMatch is
    // null): liveMatch then rests on the fixture flag alone or is unknown, so it can't be told apart from "no match" and
    // the status reports it as unknown. Absent from older plugins (taken as answered).
    [JsonPropertyName("duringMatchAnswered")]
    public bool? DuringMatchAnswered { get; set; }

    // The Continue button's State and whether a save is open, as the guard read them (the flow tool needs both).
    [JsonPropertyName("continueState")]
    public string? ContinueState { get; set; }

    [JsonPropertyName("saveLoaded")]
    public bool? SaveLoaded { get; set; }

    [JsonPropertyName("date")]
    public string? Date { get; set; }
}
