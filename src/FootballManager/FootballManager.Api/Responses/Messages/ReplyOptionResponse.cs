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

    /// <summary>False when MCPFM can't send it (a dialog or a panel opens): notSupported says why.</summary>
    public bool IsSupported { get; set; }

    public string? NotSupported { get; set; }
}
