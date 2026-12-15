namespace FootballManager.Domain.Messages;

/// <summary>The message the user has open on the Messages screen, and the answers its card offers.</summary>
public class OpenMessageCard
{
    /// <summary>The open message's id (the inbox's id).</summary>
    public int MessageId { get; set; }

    /// <summary>Identifies the card the game opened (its SpeakTo record): another card for the same message is another id.</summary>
    public string CardId { get; set; } = string.Empty;

    /// <summary>Set when a card is open in the game but can't be told apart (the plugin's own note): nothing may be answered.</summary>
    public string? Problem { get; set; }

    /// <summary>Set when the answers could not be fully classified (the game's reply event id wasn't resolved).</summary>
    public string? Note { get; set; }

    public List<MessageReplyOption> Options { get; set; } = [];
}
