using FootballManager.Domain.Writes;

namespace FootballManager.Domain.Messages;

/// <summary>An answer to an inbox message, sent through its open card in the game, or planned by a dry run.</summary>
public class MessageReplyChange
{
    /// <summary>False for a dry run, which only checks.</summary>
    public bool Applied { get; set; }

    public int MessageId { get; set; }
    public string Title { get; set; } = string.Empty;

    /// <summary>The answer picked.</summary>
    public MessageReplyOption Chosen { get; set; } = new();

    /// <summary>All the answers the card offers, for the user to check the pick against.</summary>
    public List<MessageReplyOption> Options { get; set; } = [];

    /// <summary>After applying: the game shows the message as answered, and the answer it wrote.</summary>
    public bool HasReplied { get; set; }

    public string? LatestResponse { get; set; }

    /// <summary>Applied and the game shows the message answered.</summary>
    public bool Done { get; set; }

    /// <summary>The game refused the answer: it wasn't sent.</summary>
    public bool Failed { get; set; }

    /// <summary>Sent, but the game stopped answering or didn't show the message as answered.</summary>
    public bool Unknown { get; set; }

    /// <summary>What a plan token binds to: the message, the answer and the numbers it sends, and the card.</summary>
    public string StepKey { get; set; } = string.Empty;

    /// <summary>The plugin's own description of the event it would send, for comparing with what the game sends.</summary>
    public System.Text.Json.JsonElement? WirePlan { get; set; }

    public List<string> Notes { get; set; } = [];

    /// <summary>The one step of an answer: planned, done, refused, or not confirmed.</summary>
    public StepCounts Counts => new()
    {
        Planned = Applied || Failed ? 0 : 1,
        Done = Done ? 1 : 0,
        Failed = Failed ? 1 : 0,
        Unknown = Unknown ? 1 : 0
    };

    public string Summary => Counts.Describe();
}
