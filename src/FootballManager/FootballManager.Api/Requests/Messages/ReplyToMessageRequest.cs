namespace FootballManager.Api.Requests.Messages;

public class ReplyToMessageRequest
{
    /// <summary>The message's id, from the inbox. It must be the message open on the Messages screen in the game.</summary>
    public int MessageId { get; set; }

    /// <summary>The answer: its index (a number) or its exact label, as get_inbox lists them with includeReplies.</summary>
    public string Option { get; set; } = string.Empty;
}
