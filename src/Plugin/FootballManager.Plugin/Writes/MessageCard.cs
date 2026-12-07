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
// item it expects to be open, and the response id, value and action id of the answer), after checking that the open
// card is that news item and that its Actions hold an answer with exactly those numbers. The card is taken only when
// it is unambiguous: one SpeakTo, and, in the nearest ancestor of that SpeakTo that has both, one sender and one news
// item (a template may bind the same record in several nodes: they must agree). Anything else is refused, not guessed.
// The values are read from the tree untruncated but bounded (MaxActionsLength), unlike /bindings.
internal static class MessageCard
{
    private const string PagePrefix = "Messages-Page";
    private const string SpeakToName = "SpeakTo";
    private const string NpcName = "NPC";
    private const string NewsItemName = "NewsItem";
    private const string ActionsName = "Actions";
    private const string ReplyEvent = "EventFmxNewsResponseAction";
    private const int MaxSearchDepth = 12;
    // Per search (each name looked for under each scope), so one big card can't starve another search.
    private const int MaxNodesVisited = 20000;
    private const int MaxActionsLength = 60000;

    private sealed record Card(Bindings.Node SpeakTo, Bindings.Node Npc, Bindings.Node NewsItem, Bindings.Node? Actions, int? NewsItemId);

    private sealed class Budget
    {
        public int Left = MaxNodesVisited;
        public bool Exceeded;
    }

    // The card as the game shows it now: what the open message offers. Main thread (reads the binding tree).
    public static string Describe()
    {
        var card = Find(out var problem);

        if (card is null)
        {
            return Data.Json.Serialize(new Dictionary<string, object?>
            {
                ["open"] = false,
                ["ambiguous"] = problem is not null,
                ["note"] = problem ?? "No message card is open on the Messages screen. Open the message in the game to read its answers."
            });
        }

        var actions = card.Actions is null ? null : TypedValueReader.Read(GameBindings.ValueOf(card.Actions));
        var actionsText = Data.Json.Compact(actions);

        return Data.Json.Serialize(new Dictionary<string, object?>
        {
            ["open"] = true,
            ["newsItemId"] = card.NewsItemId,
            ["newsItem"] = Read(card.NewsItem),
            ["speakTo"] = Read(card.SpeakTo),
            ["npc"] = Read(card.Npc),
            ["actions"] = actionsText.Length <= MaxActionsLength ? actions : null,
            ["actionsTruncated"] = actionsText.Length > MaxActionsLength
        });
    }

    // Sends the answer the action holds, to the open card of the message named. Main thread work inside; the caller
    // holds the write guard's latch, verified right before the event goes. A dry run builds the same event and says
    // what it would send.
    public static Task<string> ReplyAsync(int newsItemId, int responseId, int responseValue, uint actionId, string? cardId, bool send, WriteLatch latch)
    {
        return MainThreadDispatcher.RunAsync(() =>
        {
            var card = Find(out var problem);

            if (card is null)
            {
                throw new ArgumentException(problem is not null
                    ? $"{problem} Nothing was sent."
                    : "No message card is open on the Messages screen: open the message in the game first. Nothing was sent.");
            }

            if (card.NewsItemId is not { } open)
            {
                throw new ArgumentException(
                    $"The message open in the game couldn't be identified, so it can't be told to be {newsItemId}: nothing was sent.");
            }

            if (open != newsItemId)
            {
                throw new ArgumentException(
                    $"The message open in the game is {open}, not {newsItemId}: nothing was sent. Open message {newsItemId} in the game first.");
            }

            if (!SameCard(card, cardId))
            {
                throw new ArgumentException("The card open in the game is not the one the answer was read from: it was closed and opened again. Nothing was sent.");
            }

            var actions = card.Actions is null ? (JsonElement?)null : JsonDocument.Parse(Data.Json.Compact(TypedValueReader.Read(GameBindings.ValueOf(card.Actions)))).RootElement;

            if (actions is not { } held || !Holds(held, responseId, responseValue, actionId))
            {
                throw new ArgumentException(
                    $"The open card offers no answer with response {responseId}/{responseValue} and action {actionId}: it changed since it was read. Nothing was sent.");
            }

            if (held.ValueKind != JsonValueKind.Object || Property(held, "NpcCount") is not { ValueKind: JsonValueKind.Number } count || !count.TryGetInt32(out var npcs))
            {
                throw new ArgumentException("The open card doesn't say how many people it is addressed to, so it can't be answered from here. Nothing was sent.");
            }

            if (npcs != 1)
            {
                throw new ArgumentException($"The open card is addressed to {npcs} people, not one: it can't be answered from here. Nothing was sent.");
            }

            var target = TypedValueReader.AsReference(GameBindings.ValueOf(card.SpeakTo))
                         ?? throw new ArgumentException("The open card has no SpeakTo record to answer: nothing was sent.");
            var npcValue = GameBindings.ValueOf(card.Npc)
                           ?? throw new ArgumentException("The open card has no sender to answer: nothing was sent.");

            // The outer record is a plain Record, as the game sends it (Ref<Record>{NPC, ActionResponseId, ...}).
            using var template = JsonDocument.Parse(
                "{\"$type\":\"Record\",\"NPC\":\"@npc\",\"ActionResponseId\":" + responseId + ",\"ActionResponseValue\":" + responseValue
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

    // Whether the open card's SpeakTo ids are exactly those the caller read (a JSON object of name to number).
    private static bool SameCard(Card card, string? cardId)
    {
        if (string.IsNullOrWhiteSpace(cardId) || TypedValueReader.AsReference(GameBindings.ValueOf(card.SpeakTo)) is not { } reference)
        {
            return false;
        }

        if (TypedValueReader.ReadReference(reference).GetValueOrDefault("ids") is not Dictionary<string, int> now)
        {
            return false;
        }

        try
        {
            using var expected = JsonDocument.Parse(cardId);

            if (expected.RootElement.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            var read = expected.RootElement.EnumerateObject().ToList();

            return read.Count == now.Count
                   && read.All(property => property.Value.ValueKind == JsonValueKind.Number
                                           && property.Value.TryGetInt32(out var value)
                                           && now.TryGetValue(property.Name, out var current) && current == value);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    // Whether any answer row of the card carries exactly these numbers (the rows' names as the game gives them; a
    // missing action id is 0, as the game sends it).
    private static bool Holds(JsonElement actions, int responseId, int responseValue, uint actionId)
    {
        foreach (var list in new[] { "ActionsForDropdown", "ActionsForButtonsList" })
        {
            if (Property(actions, list) is not { ValueKind: JsonValueKind.Array } rows)
            {
                continue;
            }

            foreach (var item in rows.EnumerateArray())
            {
                var row = Property(item, "RowData") is { ValueKind: JsonValueKind.Object } wrapped ? wrapped : item;

                if (IsPlainAnswer(row)
                    && Whole(row, "ActionResponseId", "ResponseId") == responseId
                    && Whole(row, "ActionResponseValue", "ResponseValue") == responseValue
                    && (Whole(row, "ActionID", "ActionId") ?? 0) == actionId)
                {
                    return true;
                }
            }
        }

        return false;
    }

    // The row still meets what the tool needs to send it (as MessageCardReader requires when it lists it): enabled, a
    // plain answer button, nothing to confirm, no data or props to carry, nothing else to start or open.
    private static bool IsPlainAnswer(JsonElement row)
    {
        static bool Flag(JsonElement row, string name) => Property(row, name) is { ValueKind: JsonValueKind.True };

        static bool Content(JsonElement row, string name) => Property(row, name) switch
        {
            { ValueKind: JsonValueKind.Object } value => value.EnumerateObject().Any(),
            { ValueKind: JsonValueKind.Array } value => value.GetArrayLength() > 0,
            _ => false
        };

        return !Flag(row, "IsDisabled")
               && Flag(row, "IsSimpleButton")
               && !Flag(row, "IsPopupButton") && !Flag(row, "IsOpenPanelAction") && !Flag(row, "IsHeader")
               && !Flag(row, "IsExitButton") && !Flag(row, "IsContinueMatchFlowButton")
               && !Flag(row, "RequiresConfirmation") && !Content(row, "ConfirmationStrings") && !Content(row, "OkStrings")
               && !Content(row, "ActionData") && !Content(row, "ActionProps")
               && (Whole(row, "ResponseActionId") ?? -1) == -1
               && (Whole(row, "DynamicCardId") ?? -1) == -1;
    }

    private static JsonElement? Property(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        foreach (var property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return property.Value;
            }
        }

        return null;
    }

    private static long? Whole(JsonElement row, params string[] names)
    {
        foreach (var name in names)
        {
            if (Property(row, name) is { ValueKind: JsonValueKind.Number } value && value.TryGetInt64(out var number))
            {
                return number;
            }
        }

        return null;
    }

    private static object? Read(Bindings.Node? node)
    {
        return node is null ? null : TypedValueReader.Read(GameBindings.ValueOf(node));
    }

    // A node's record, as text to compare two nodes by (null when it holds none).
    private static string? RefKey(Bindings.Node node)
    {
        return TypedValueReader.AsReference(GameBindings.ValueOf(node)) is { } reference
            ? Data.Json.Compact(TypedValueReader.ReadReference(reference))
            : null;
    }

    // The news item's UniqueId, from the reference the card binds.
    private static int? NewsItemIdOf(Bindings.Node node)
    {
        if (TypedValueReader.AsReference(GameBindings.ValueOf(node)) is not { } reference)
        {
            return null;
        }

        return TypedValueReader.ReadReference(reference).GetValueOrDefault("ids") is Dictionary<string, int> ids
               && ids.TryGetValue("UniqueId", out var id)
            ? id
            : null;
    }

    // The root the Messages screen opened for the card has a "Messages-Page" node; under it, a few levels down (their
    // names are template numbers that differ by card type), the SpeakTo, and near it its sender and the news item.
    // Null with a problem when what's there can't be told apart; null without one when no card is open.
    private static Card? Find(out string? problem)
    {
        problem = null;
        var speakTos = new List<(Bindings.Node Node, List<Bindings.Node> Path)>();

        for (var root = GameBindings.Get().m_root.m_firstChild; root is not null; root = root.m_nextSibling)
        {
            for (var page = root.m_firstChild; page is not null; page = page.m_nextSibling)
            {
                if (page.m_name is null || !page.m_name.StartsWith(PagePrefix, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var budget = new Budget();
                Collect(page, SpeakToName, MaxSearchDepth, budget, [page], speakTos);

                if (budget.Exceeded)
                {
                    problem = "The open card is too large to search for its answers safely.";
                    return null;
                }
            }
        }

        if (speakTos.Count == 0)
        {
            return null;
        }

        var distinct = speakTos.Select(found => RefKey(found.Node)).Where(key => key is not null).Distinct().Count();

        if (distinct != 1 || speakTos.Any(found => RefKey(found.Node) is null))
        {
            problem = distinct > 1
                ? "More than one message card is open: close the others in the game."
                : "The open card's SpeakTo holds no record, so it can't be answered.";
            return null;
        }

        var (speakTo, path) = speakTos[0];

        // The nearest ancestor of the SpeakTo that has both a sender and a news item: that is its own card.
        for (var i = path.Count - 1; i >= 0; i--)
        {
            var npcs = new List<(Bindings.Node Node, List<Bindings.Node> Path)>();
            var newsItems = new List<(Bindings.Node Node, List<Bindings.Node> Path)>();
            var npcBudget = new Budget();
            var newsBudget = new Budget();

            Collect(path[i], NpcName, MaxSearchDepth, npcBudget, [path[i]], npcs);
            Collect(path[i], NewsItemName, MaxSearchDepth, newsBudget, [path[i]], newsItems);

            if (npcBudget.Exceeded || newsBudget.Exceeded)
            {
                problem = "The open card is too large to search for its sender and message safely.";
                return null;
            }

            if (npcs.Count == 0 || newsItems.Count == 0)
            {
                continue;
            }

            if (npcs.Select(found => RefKey(found.Node)).Distinct().Count() != 1
                || newsItems.Select(found => RefKey(found.Node)).Distinct().Count() != 1)
            {
                problem = "The open card names more than one sender or message: it can't be told which to answer.";
                return null;
            }

            return new Card(speakTo, npcs[0].Node, newsItems[0].Node, GameBindings.FindChild(speakTo, ActionsName), NewsItemIdOf(newsItems[0].Node));
        }

        problem = "The open card has no sender and message beside its answers, so it can't be answered.";
        return null;
    }

    // Every descendant of the name that holds a record, with the nodes above it.
    private static void Collect(
        Bindings.Node from, string name, int depth, Budget budget, List<Bindings.Node> path,
        List<(Bindings.Node Node, List<Bindings.Node> Path)> found)
    {
        if (depth <= 0 || budget.Exceeded)
        {
            return;
        }

        for (var child = from.m_firstChild; child is not null; child = child.m_nextSibling)
        {
            if (--budget.Left < 0)
            {
                budget.Exceeded = true;
                return;
            }

            if (string.Equals(child.m_name, name, StringComparison.OrdinalIgnoreCase)
                && TypedValueReader.AsReference(GameBindings.ValueOf(child)) is not null)
            {
                found.Add((child, [.. path]));
            }

            path.Add(child);
            Collect(child, name, depth - 1, budget, path, found);
            path.RemoveAt(path.Count - 1);

            if (budget.Exceeded)
            {
                return;
            }
        }
    }
}
