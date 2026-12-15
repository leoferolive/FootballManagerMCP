namespace FootballManager.Api.Responses.Messages;

public class InboxResponse
{
    /// <summary>How many messages the list holds: the whole inbox, or the unread ones.</summary>
    public int Total { get; set; }

    public int? Unread { get; set; }

    /// <summary>The messages listed here.</summary>
    public int Count { get; set; }

    public List<InboxMessageResponse> Messages { get; set; } = [];

    /// <summary>Things the caller should know about the answer (a reply list not read, a message sent without a title); null when none.</summary>
    public List<string>? Warnings { get; set; }
}
