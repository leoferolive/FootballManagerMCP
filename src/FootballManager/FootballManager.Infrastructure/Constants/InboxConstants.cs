namespace FootballManager.Infrastructure.Constants;

// The user's inbox, on the user's manager with the user's manager and team as contexts. The whole inbox is the
// portal's message list, which takes the tab shown and the text it's searched for (none).
internal static class InboxConstants
{
    public const string Messages = "HumanPortalFilteredMessages";
    public const string UnreadMessages = "HumanPortalUnreadMessages";
    public const string UnreadCount = "NumberUnreadMessages";

    public const string Tab = "PortalMessagesTab";
    public const int AllMessagesTab = 0;
    public const string SearchText = "StringType";

    // On a message.
    public const string Date = "Date";
    public const string Time = "NewsItemTimeSent";
    public const string Sender = "NewsPersonSender.Name";
    public const string Title = "NewsTitleString";
    public const string Subtitle = "HeadlineSubTitle";
    public const string Body = "NewsBodyString";
    public const string IsRead = "NewsItemHasBeenRead";
    public const string IsImportant = "NewsItemIsImportant";
    public const string IsPriority = "NewsItemIsPriority";
    public const string CanReply = "CanRespond";
    public const string HasReplied = "NewsHasResponded";
    // The kind of card the message opens (NewsItemAction) and the text of the answer already given.
    public const string ActionType = "NewsActionData.NewsItemAction";
    public const string LatestResponse = "LatestResponseString";
    // The message's conversation with the sender: the game won't move on to the next day while one of its messages has a
    // required answer pending.
    public const string MustReply = "SpeakTo.Actions.HasRequiredAction";
    public const string IsForwarded = "IsForwarded";
    public const string Source = "NewsMediaSource.Name";

    // The answers of the message open on the Messages screen: the plugin reads the open card (/message-card) and sends the
    // answer (/reply-message), since the card's answers live in the screen's own bindings, not in the message's data. The
    // event is sent by the plugin by name; the game's number for it is only checked here.
    public const string CardEndpoint = "/message-card";
    public const string ReplyEndpoint = "/reply-message";
    public const string ReplyEvent = "EventFmxNewsResponseAction";

    public const string PluginPredatesMessageCard =
        "The MCPFM plugin in the game predates answering messages (it has no /message-card): update/rebuild the plugin, "
        + "close and reopen the game. Nothing was sent.";

    // A forwarded message attaches the article; any other attaches itself.
    public const string Article = "AttachmentsNewsItem.NewsBodyString";

    public static readonly string[] MessageProperties =
    [
        GameConstants.UniqueId, Date, Time, Sender, Title, Subtitle, Body, IsRead, IsImportant, IsPriority, CanReply,
        HasReplied, MustReply, ActionType, LatestResponse, IsForwarded, Source
    ];
}
