namespace FootballManager.Domain.Messages;

/// <summary>The message the user has open on the Messages screen, and the answers its card offers.</summary>
public class OpenMessageCard
{
    /// <summary>The open message's id (the inbox's id).</summary>
    public int MessageId { get; set; }

    /// <summary>Identifies the card the game opened (its SpeakTo record): another card for the same message is another id.</summary>
    public string CardId { get; set; } = string.Empty;

    public List<MessageReplyOption> Options { get; set; } = [];
}
