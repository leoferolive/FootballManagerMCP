namespace FootballManager.Domain.Messages;

/// <summary>A message in the user's inbox, as the game writes it (in its display language).</summary>
public class InboxMessage
{
    public int Id { get; set; }

    /// <summary>"2026-11-21".</summary>
    public string? Date { get; set; }

    /// <summary>"16:43".</summary>
    public string? Time { get; set; }

    public string? Sender { get; set; }
    public string Title { get; set; } = string.Empty;

    /// <summary>What it's about, e.g. the club or the competition.</summary>
    public string? Subtitle { get; set; }

    public string? Body { get; set; }

    public bool IsRead { get; set; }
    public bool IsImportant { get; set; }
    public bool IsPriority { get; set; }

    /// <summary>The game offers replies to it (the answers it lists in the message).</summary>
    public bool CanReply { get; set; }

    public bool HasReplied { get; set; }

    /// <summary>The game waits for an answer to it before it moves on to the next day.</summary>
    public bool MustReply { get; set; }

    /// <summary>
    /// The game's kind of card for the message (its NewsItemAction), which decides what answers it offers. The same
    /// number can come with different messages: it's a card type, not a message type.
    /// </summary>
    public int? ActionType { get; set; }

    /// <summary>The text of the answer already given, as the game words it ("Discutiu o assunto com ...").</summary>
    public string? LatestResponse { get; set; }

    /// <summary>The message is the one open on the Messages screen in the game, so its answers can be read and sent.</summary>
    public bool IsOpen { get; set; }

    /// <summary>The answers the open message offers (only asked for, and only for the message open in the game).</summary>
    public List<MessageReplyOption>? ReplyOptions { get; set; }

    /// <summary>A press article passed on by the club's staff.</summary>
    public bool IsForwarded { get; set; }

    /// <summary>The paper or site a forwarded article comes from.</summary>
    public string? Source { get; set; }

    /// <summary>A forwarded article's text, when asked for.</summary>
    public string? Article { get; set; }
}
