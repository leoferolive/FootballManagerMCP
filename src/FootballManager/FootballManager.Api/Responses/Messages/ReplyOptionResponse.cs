namespace FootballManager.Api.Responses.Messages;

/// <summary>An answer the game offers on a message's card, as it words it.</summary>
public class ReplyOptionResponse
{
    /// <summary>Its place among the answers, from 0: pass it (or the label) as reply_to_message's option.</summary>
    public int Index { get; set; }

    public required string Label { get; set; }

    /// <summary>Only sent when true: the game greys it out.</summary>
    public bool? IsDisabled { get; set; }

    public bool? IsRecommended { get; set; }

    /// <summary>Reply (sent as the message's answer), OpensScreen (opens one of the game's screens or the message's own action) or Other.</summary>
    public required string Kind { get; set; }

    /// <summary>The question the game asks before running it.</summary>
    public string? Confirmation { get; set; }

    /// <summary>False when MCPFM can't send it (a dialog or a panel opens): notSupported says why.</summary>
    public bool IsSupported { get; set; }

    public string? NotSupported { get; set; }
}
