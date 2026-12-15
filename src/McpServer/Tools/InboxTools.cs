using System.ComponentModel;
using System.Net.Http.Json;
using ModelContextProtocol.Server;

namespace McpServer.Tools;

[McpServerToolType]
public static class InboxTools
{
    [McpServerTool(Name = "get_inbox", Title = "Inbox", ReadOnly = true, OpenWorld = false)]
    [Description("Get the user's inbox from their running Football Manager 27 save, read live from the game, newest " +
                 "first: staff reports (injuries, fitness tests, training, scouting, opposition reports), the board, " +
                 "players asking to talk, press conferences, and press articles the staff forward. For each message: " +
                 "its id, date and time, sender, title, subtitle (what it's about), body, whether it's been read, and " +
                 "flags the game sets: isImportant, isPriority, canReply (the game offers answers to pick in the " +
                 "message), hasReplied, mustReply (the game won't move on to the next day until it is answered; only sent when " +
                 "true), latestResponse (the answer already given, in the game's words), actionType (the " +
                 "game's card type for the message, a number: the same one can come with different kinds of message), " +
                 "isForwarded (a press article; source is where it was published). Also the " +
                 "inbox's total and how many are unread, and warnings when the game sent some messages without a title " +
                 "(it may be busy). Text is in the game's display language. This only reads: " +
                 "it doesn't mark anything as read. A message's answers (what reply_to_message sends) exist in the " +
                 "game only for the message OPEN on its Messages screen: with includeReplies, that message (isOpen) " +
                 "carries replyOptions, each with index, label, isDisabled, isRecommended, kind (Reply: sends the answer; OpensScreen: " +
                 "opens one of the game's screens or the message's own action, e.g. a contract offer, which isn't an " +
                 "answer; Other), confirmation (the question the game asks before running it) and isSupported (false, with " +
                 "notSupported, when it opens a dialog or panel the tool doesn't drive). If none is open, a warning " +
                 "says so: ask the user to open the message in the game. Returns an error when the game isn't running " +
                 "or no save is loaded.")]
    public static async Task<string> GetInbox(
        IHttpClientFactory httpFactory,
        [Description("Only the unread messages.")]
        bool unreadOnly = false,
        [Description("At most this many messages (1-100), 20 by default. A message is about 300 bytes, more with articles.")]
        int? limit = null,
        [Description("Skip this many of the newest, to page back through older messages.")]
        int skip = 0,
        [Description("Include the text of the press articles staff forward (about 1 KB each).")]
        bool includeArticles = false,
        [Description("Add the answers the message open on the game's Messages screen offers (its replyOptions); only that message has them.")]
        bool includeReplies = false,
        CancellationToken cancellationToken = default)
    {
        var http = httpFactory.CreateClient("FootballManagerApi");

        var query = $"unreadOnly={unreadOnly.ToString().ToLowerInvariant()}" +
                    (limit is { } max ? $"&limit={max}" : string.Empty) +
                    $"&skip={skip}" +
                    $"&includeArticles={includeArticles.ToString().ToLowerInvariant()}" +
                    $"&includeReplies={includeReplies.ToString().ToLowerInvariant()}";

        var response = await http.GetAsync($"/api/v1/inbox?{query}", cancellationToken);
        return await response.ReadContentOrError(cancellationToken);
    }

    [McpServerTool(Name = "reply_to_message", Title = "Reply to a message", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description("Answer an inbox message with one of the answers the game offers on its card, as the user's click " +
                 "would (a scout report's \"add to the list\" button, say). The game builds a message's answers only " +
                 "for the message OPEN on its Messages screen, so the user must open the message in the game first: " +
                 "call get_inbox with includeReplies to see the open message (isOpen) and its replyOptions, then pick " +
                 "one by index or exact label. If the message isn't the one open, nothing is sent and the answer says " +
                 "which is. Only plain answer buttons are sent: an answer that opens a dialog or a panel (a contract " +
                 "offer, a player conversation, a list to tick) comes back as not supported, with the labels, for the " +
                 "user to answer in the game. Answers can have consequences the game doesn't undo (promises to " +
                 "players, a stand to the press): show the user the message, the answer and the game's wording first. " +
                 "By default a dry run that says which answer would be sent. After applying, the message is read back: " +
                 "hasReplied and latestResponse, the game's own wording of what was done; if the game doesn't show it, " +
                 "the step is Unknown (check the game). Refused while a match is being played. Needs a plugin that " +
                 "can read the open card; an older one is refused with a message to update it. " +
                 WriteReports.ResultNote + PlanTokenQuery.ApplyNote)]
    public static async Task<string> ReplyToMessage(
        IHttpClientFactory httpFactory,
        [Description("The message's id, from get_inbox. It must be the message open in the game.")]
        int messageId,
        [Description("The answer: its index (a number) or its exact label, from get_inbox's replyOptions.")]
        string option,
        [Description("False (the default) only checks. True sends the answer: only once the user has agreed.")]
        bool apply = false,
        [Description(PlanTokenQuery.ArgumentDescription)]
        string? planToken = null,
        CancellationToken cancellationToken = default)
    {
        var http = httpFactory.CreateClient("FootballManagerApi");

        var response = await http.PostAsJsonAsync(
            $"/api/v1/inbox/reply?{PlanTokenQuery.Of(apply, planToken)}",
            new { messageId, option }, cancellationToken);

        return await response.ReadWriteReportOrError("get_inbox", cancellationToken);
    }
}
