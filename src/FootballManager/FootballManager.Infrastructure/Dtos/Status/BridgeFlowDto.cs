using System.Text.Json;
using System.Text.Json.Serialization;
using FootballManager.Infrastructure.Constants;

namespace FootballManager.Infrastructure.Dtos.Status;

// The game's own flow values (root game): its date and whether it is processing.
internal sealed class BridgeFlowGameDto
{
    [JsonPropertyName(StatusConstants.GameDate)]
    public string? Date { get; set; }

    [JsonPropertyName(FlowConstants.GameProcessing)]
    public bool? Processing { get; set; }
}

// What the user's manager says of the flow: messages waiting and the next match.
internal sealed class BridgeFlowHumanDto
{
    [JsonPropertyName(FlowConstants.MustRespond)]
    public int? MustRespond { get; set; }

    [JsonPropertyName(InboxConstants.UnreadCount)]
    public int? Unread { get; set; }

    [JsonPropertyName(FlowConstants.NextFixtureDate)]
    public string? NextFixtureDate { get; set; }

    [JsonPropertyName(StatusConstants.NextFixture)]
    public JsonElement? NextFixture { get; set; }
}
