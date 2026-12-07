using System.Text.Json;
using FM.GamePlugin;
using FootballManager.Plugin.Data;
using SI.Bindable;
using SI.Core;
using SI.Interop;

namespace FootballManager.Plugin.Writes;

// The message the user has open on the Messages screen, and answering it. The answers a message offers aren't a property
// of the message: the screen builds them for the card it opens (a "SpeakTo" with its actions, the sender and the news
// item), under a binding root of its own that exists only while the card is up. So this reads that card from the
// game's live binding tree, as /bindings shows it, and answers it as the screen's buttons do: EventFmxNewsResponseAction,
// aimed at the card's SpeakTo, carrying the sender and the response the chosen action holds.
//
// Reading is /message-card (no write). Answering is /reply-message, which sends only what the caller names (the news
// item it expects to be open, and the response id and value of the action), after checking that the open card is that
// news item. The values are read from the tree untruncated but bounded (MaxActionsLength), unlike /bindings.
internal static class MessageCard
{
    private const string PagePrefix = "Messages-Page";
    private const string SpeakToName = "SpeakTo";
    private const string NpcName = "NPC";
    private const string NewsItemName = "NewsItem";
    private const string ActionsName = "Actions";
    private const string ReplyEvent = "EventFmxNewsResponseAction";
    private const int MaxSearchDepth = 12;
    private const int MaxNodesVisited = 20000;
    private const int MaxActionsLength = 60000;

    private sealed record Card(Bindings.Node SpeakTo, Bindings.Node? Npc, Bindings.Node? NewsItem, Bindings.Node? Actions);

    // The card as the game shows it now: what the open message offers. Main thread (reads the binding tree).
    public static string Describe()
    {
        var card = Find();

        if (card is null)
        {
            return Data.Json.Serialize(new Dictionary<string, object?>
            {
                ["open"] = false,
                ["note"] = "No message card is open on the Messages screen. Open the message in the game to read its answers."
            });
        }

        var actions = card.Actions is null ? null : TypedValueReader.Read(GameBindings.ValueOf(card.Actions));
        var actionsText = Data.Json.Compact(actions);

        return Data.Json.Serialize(new Dictionary<string, object?>
        {
            ["open"] = true,
            ["newsItemId"] = NewsItemIdOf(card),
            ["newsItem"] = Read(card.NewsItem),
            ["speakTo"] = Read(card.SpeakTo),
            ["npc"] = Read(card.Npc),
            ["actions"] = actionsText.Length <= MaxActionsLength ? actions : null,
            ["actionsTruncated"] = actionsText.Length > MaxActionsLength
        });
    }

    // Sends the answer the action holds, to the open card of the message named. Main thread work inside; the caller
    // holds the write guard's latch, verified right before the event goes.
    public static Task<string> ReplyAsync(int newsItemId, int responseId, int responseValue, uint actionId, bool send, WriteLatch latch)
    {
        return MainThreadDispatcher.RunAsync(() =>
        {
            var card = Find() ?? throw new ArgumentException(
                "No message card is open on the Messages screen: open the message in the game first.");

            var open = NewsItemIdOf(card);

            if (open != newsItemId)
            {
                throw new ArgumentException(
                    $"The message open in the game is {(open is { } id ? id.ToString() : "unknown")}, not {newsItemId}: nothing was sent. Open message {newsItemId} in the game first.");
            }

            var target = TypedValueReader.AsReference(GameBindings.ValueOf(card.SpeakTo))
                         ?? throw new ArgumentException("The open card has no SpeakTo record to answer: nothing was sent.");
            var npcValue = (card.Npc is null ? null : GameBindings.ValueOf(card.Npc))
                           ?? throw new ArgumentException("The open card has no sender to answer: nothing was sent.");

            using var template = JsonDocument.Parse(
                "{\"NPC\":\"@npc\",\"ActionResponseId\":" + responseId + ",\"ActionResponseValue\":" + responseValue
                + ",\"ActionID\":\"u:" + actionId + "\",\"ActionProps\":{},\"ActionData\":{}}");
            var data = RecordBuilder.Build(template.RootElement, new Dictionary<string, TypedValue> { ["@npc"] = npcValue });
            var eventId = NativeEventSender.ParseEvent(ReplyEvent);

            var sent = new RecordedEvent(InteropRecorder.NativeType, InteropRecorder.EventName(eventId));
            sent.AddNote("event", ReplyEvent);
            sent.AddNote("eventId", eventId);
            sent.AddReference("Target", target);
            sent.AddValue("Data", data);

            if (send)
            {
                latch.Verify();
                Subsystems.Get<GameInteropSubsystem>().SendEvent(eventId, target, data);
            }

            return Data.Json.Serialize(new Dictionary<string, object?>
            {
                ["event"] = ReplyEvent,
                ["dryRun"] = !send,
                ["newsItemId"] = newsItemId,
                ["sent"] = sent.Description
            });
        });
    }

    private static object? Read(Bindings.Node? node)
    {
        return node is null ? null : TypedValueReader.Read(GameBindings.ValueOf(node));
    }

    // The news item's UniqueId, from the reference the card binds.
    private static int? NewsItemIdOf(Card card)
    {
        if (card.NewsItem is null || TypedValueReader.AsReference(GameBindings.ValueOf(card.NewsItem)) is not { } reference)
        {
            return null;
        }

        return TypedValueReader.ReadReference(reference).GetValueOrDefault("ids") is Dictionary<string, int> ids
               && ids.TryGetValue("UniqueId", out var id)
            ? id
            : null;
    }

    // The root the Messages screen opened for the card has a "Messages-Page" node; under it, a few levels down (their
    // names are template numbers that differ by card type), the SpeakTo, its sender and the news item.
    private static Card? Find()
    {
        var visited = 0;

        for (var root = GameBindings.Get().m_root.m_firstChild; root is not null; root = root.m_nextSibling)
        {
            for (var page = root.m_firstChild; page is not null; page = page.m_nextSibling)
            {
                if (page.m_name is null || !page.m_name.StartsWith(PagePrefix, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var speakTo = FindDescendant(page, SpeakToName, MaxSearchDepth, ref visited);

                if (speakTo is null)
                {
                    continue;
                }

                return new Card(
                    speakTo,
                    FindDescendant(page, NpcName, MaxSearchDepth, ref visited),
                    FindDescendant(page, NewsItemName, MaxSearchDepth, ref visited, withValue: true),
                    GameBindings.FindChild(speakTo, ActionsName));
            }
        }

        return null;
    }

    private static Bindings.Node? FindDescendant(Bindings.Node from, string name, int depth, ref int visited, bool withValue = false)
    {
        if (depth <= 0)
        {
            return null;
        }

        for (var child = from.m_firstChild; child is not null; child = child.m_nextSibling)
        {
            if (++visited > MaxNodesVisited)
            {
                return null;
            }

            if (string.Equals(child.m_name, name, StringComparison.OrdinalIgnoreCase)
                && (!withValue || TypedValueReader.AsReference(GameBindings.ValueOf(child)) is not null))
            {
                return child;
            }

            if (FindDescendant(child, name, depth - 1, ref visited, withValue) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
