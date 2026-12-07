namespace FootballManager.Domain.Messages;

/// <summary>An answer the game offers on the message card open on the Messages screen, as it words it.</summary>
public class MessageReplyOption
{
    /// <summary>Its place among the card's answers, from 0: what reply_to_message's option takes.</summary>
    public int Index { get; set; }

    public string Label { get; set; } = string.Empty;

    /// <summary>The game greys it out: it can't be picked now.</summary>
    public bool IsDisabled { get; set; }

    public bool IsRecommended { get; set; }

    /// <summary>
    /// MCPFM can send it: a plain answer button. One that opens a dialog or a panel (a popup, a negotiation, a list to
    /// tick) is shown but not sent, see <see cref="NotSupported"/>.
    /// </summary>
    public bool IsSupported { get; set; }

    /// <summary>Why it can't be sent through the tool, when it can't.</summary>
    public string? NotSupported { get; set; }

    /// <summary>What the game's action carries to answer with; kept for sending, not shown.</summary>
    public int ResponseId { get; set; }

    public int ResponseValue { get; set; }
    public uint ActionId { get; set; }
}
