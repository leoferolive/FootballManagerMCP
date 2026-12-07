using FootballManager.Api.Responses.Writes;

namespace FootballManager.Api.Responses.Messages;

public class MessageReplyResponse : PlannedWriteResponse
{
    /// <summary>The steps in one line, e.g. "1 Planned" or "1 Done": read it before the details.</summary>
    public required string Summary { get; set; }

    public required StepCountsResponse Counts { get; set; }

    public bool Applied { get; set; }
    public int MessageId { get; set; }
    public string? Title { get; set; }

    /// <summary>The answer picked.</summary>
    public required ReplyOptionResponse Chosen { get; set; }

    /// <summary>All the answers the card offers.</summary>
    public List<ReplyOptionResponse> Options { get; set; } = [];

    /// <summary>After applying: the game shows the message as answered, with the answer it wrote.</summary>
    public bool? HasReplied { get; set; }

    public string? LatestResponse { get; set; }
    /// <summary>A dry run only: the event the plugin would send (its target and data), to compare with the game's own.</summary>
    public System.Text.Json.JsonElement? WirePlan { get; set; }

    public List<string>? Notes { get; set; }
}
