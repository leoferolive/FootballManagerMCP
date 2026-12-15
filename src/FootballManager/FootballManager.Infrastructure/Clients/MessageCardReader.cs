using System.Text.Json;
using FootballManager.Domain.Messages;

namespace FootballManager.Infrastructure.Clients;

// Reads the plugin's /message-card answer: the message open on the Messages screen and the actions its card offers.
// The card's "Actions" value lists the answers twice over (as a dropdown's rows and as a buttons list); each is a row
// with the game's own field names: ActionTitle, IsDisabled, Recommended, IsPopupButton, and what the answer carries
// (the response's id and value, the action's id, its data and props). A row this can't read with certainty is shown
// but marked unsupported, never guessed at.
internal static class MessageCardReader
{
    public const string RowData = "RowData";

    private static readonly string[] Lists = ["ActionsForDropdown", "ActionsForButtonsList"];

    /// <param name="replyEvent">
    /// The game's number for the event that replies to a message (EventFmxNewsResponseAction), 0 when unknown: an answer
    /// whose row names it is a Reply.
    /// </param>
    public static OpenMessageCard? Read(JsonElement root, long replyEvent = 0)
    {
        if (root.ValueKind == JsonValueKind.Object && Property(root, "open") is { ValueKind: JsonValueKind.False }
            && Property(root, "ambiguous") is { ValueKind: JsonValueKind.True })
        {
            // A card is open but can't be told apart (several cards, no sender...): say so, never "nothing is open".
            var note = Text(root, "note");

            return new OpenMessageCard
            {
                Problem = string.IsNullOrWhiteSpace(note) ? "The card open in the game can't be told apart, so it can't be answered." : note
            };
        }

        if (root.ValueKind != JsonValueKind.Object || !(Property(root, "open") is { ValueKind: JsonValueKind.True }))
        {
            return null;
        }

        if (Property(root, "newsItemId") is not { ValueKind: JsonValueKind.Number } id || !id.TryGetInt32(out var messageId))
        {
            return null;
        }

        var card = new OpenMessageCard
        {
            MessageId = messageId,
            CardId = Property(root, "speakTo") is { } speakTo && Property(speakTo, "ids") is { } ids ? ids.GetRawText() : string.Empty
        };
        var truncated = Property(root, "actionsTruncated") is { ValueKind: JsonValueKind.True };
        var cardIdMissing = card.CardId.Length == 0;
        var npcCountOk = Property(root, "actions") is { ValueKind: JsonValueKind.Object } held
            && Property(held, "NpcCount") is { ValueKind: JsonValueKind.Number } count && count.TryGetInt32(out var npcs) && npcs == 1;

        if (Property(root, "actions") is { ValueKind: JsonValueKind.Object } actions)
        {
            foreach (var row in Rows(actions))
            {
                var option = ReadOption(row, card.Options.Count, replyEvent);

                if (card.Options.Any(existing => Same(existing, option)))
                {
                    continue;
                }

                if (!option.IsSupported)
                {
                    // Already shown unsupported for its own reason; that one is kept.
                }
                else if (cardIdMissing)
                {
                    option.IsSupported = false;
                    option.NotSupported = "the game's card carries no id to check the answer against";
                }
                else if (!npcCountOk)
                {
                    option.IsSupported = false;
                    option.NotSupported = "the card doesn't say it is addressed to exactly one person";
                }

                if (truncated)
                {
                    option.IsSupported = false;
                    option.NotSupported = "the card's answers were too long for the plugin to read whole";
                }

                card.Options.Add(option);
            }
        }

        return card;
    }

    // The same answer listed in both lists: by what it shows and what it sends.
    private static bool Same(MessageReplyOption a, MessageReplyOption b)
    {
        return a.Label == b.Label && a.ResponseId == b.ResponseId && a.ResponseValue == b.ResponseValue && a.ActionId == b.ActionId;
    }

    private static IEnumerable<JsonElement> Rows(JsonElement actions)
    {
        foreach (var name in Lists)
        {
            if (Property(actions, name) is not { ValueKind: JsonValueKind.Array } list)
            {
                continue;
            }

            foreach (var item in list.EnumerateArray())
            {
                // A dropdown's rows hold the action under RowData; a buttons list's may be the action itself.
                yield return Property(item, RowData) is { ValueKind: JsonValueKind.Object } wrapped ? wrapped : item;
            }
        }
    }

    private static MessageReplyOption ReadOption(JsonElement row, int index, long replyEvent)
    {
        var option = new MessageReplyOption
        {
            Index = index,
            Label = (Text(row, "ActionTitle") ?? string.Empty).Trim(),
            IsDisabled = Flag(row, "IsDisabled"),
            IsRecommended = Flag(row, "Recommended"),
            Kind = KindOf(row, replyEvent),
            Confirmation = ConfirmationOf(row)
        };

        var responseId = Whole(row, "ActionResponseId", "ResponseId");
        var responseValue = Whole(row, "ActionResponseValue", "ResponseValue");
        var actionIdPresent = Present(row, "ActionID", "ActionId");
        var actionId = Unsigned(row, "ActionID", "ActionId");

        option.ResponseId = responseId ?? 0;
        option.ResponseValue = responseValue ?? 0;
        option.ActionId = actionId ?? 0;

        // An allowlist: only what is known to be a plain answer button is sent. Anything the row doesn't say outright
        // (that it is a simple button), or says it is something else, is shown but not sent.
        option.NotSupported =
            option.Label.Length == 0 ? "the game's answer has no title"
            : !Flag(row, "IsSimpleButton") ? "the game doesn't mark it as a plain answer button"
            : Flag(row, "IsPopupButton") ? "it opens a dialog in the game"
            : Flag(row, "IsOpenPanelAction") ? "it opens a panel in the game"
            : Flag(row, "IsHeader") ? "it is a heading, not an answer"
            : Flag(row, "IsExitButton") || Flag(row, "IsContinueMatchFlowButton") ? "it leaves the screen or continues the game"
            : Flag(row, "RequiresConfirmation") || HasContent(row, "ConfirmationStrings") || HasContent(row, "OkStrings") ? "it asks the user to confirm in the game"
            : HasContent(row, "ActionData") || HasContent(row, "ActionProps") ? "it carries data the tool doesn't send yet"
            : Whole(row, "ResponseActionId") is { } responseAction && responseAction != -1 ? "it starts another action of the game"
            : Whole(row, "DynamicCardId") is { } dynamicCard && dynamicCard != -1 ? "it opens a card in the game"
            : actionIdPresent && actionId is null ? "the game's action id can't be read as an unsigned number"
            : responseId is null || responseValue is null ? "the game's answer doesn't show the response it sends, so it can't be sent safely"
            : null;
        option.IsSupported = option.NotSupported is null;

        return option;
    }

    // Told by the row's native event id and flags, never by its text: a click that raises the reply event answers the
    // message; one that opens a panel, a popup or runs the message's own action (a contract offer) opens a screen.
    private static AnswerKind KindOf(JsonElement row, long replyEvent)
    {
        if (replyEvent != 0 && Property(row, "Event") is { ValueKind: JsonValueKind.Number } raised
            && raised.TryGetInt64(out var eventId) && eventId == replyEvent)
        {
            return AnswerKind.Reply;
        }

        return Flag(row, "IsOpenPanelAction") || Flag(row, "IsNewsActionButton") || Flag(row, "IsPopupButton")
            ? AnswerKind.OpensScreen
            : AnswerKind.Other;
    }

    // The question the game asks before running the answer, as it words it.
    private static string? ConfirmationOf(JsonElement row)
    {
        var text = Property(row, "ConfirmationDialogData") is { ValueKind: JsonValueKind.Object } dialog ? Text(dialog, "Description") : null;

        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    // A property by name, ignoring case.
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

    private static string? Text(JsonElement row, string name)
    {
        return Property(row, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;
    }

    private static bool Flag(JsonElement row, string name)
    {
        return Property(row, name) is { ValueKind: JsonValueKind.True };
    }

    // The first of the names that holds a whole number.
    private static int? Whole(JsonElement row, params string[] names)
    {
        foreach (var name in names)
        {
            if (Property(row, name) is { ValueKind: JsonValueKind.Number } value && value.TryGetInt32(out var number))
            {
                return number;
            }
        }

        return null;
    }

    // The first of the names that holds a number in 0..uint.MaxValue (the game's UnsignedWhole).
    private static uint? Unsigned(JsonElement row, params string[] names)
    {
        foreach (var name in names)
        {
            if (Property(row, name) is { ValueKind: JsonValueKind.Number } value && value.TryGetUInt32(out var number))
            {
                return number;
            }
        }

        return null;
    }

    // Whether any of the names is there at all (even null or unreadable).
    private static bool Present(JsonElement row, params string[] names)
    {
        return names.Any(name => Property(row, name) is { ValueKind: not JsonValueKind.Null and not JsonValueKind.Undefined });
    }

    private static bool HasContent(JsonElement row, string name)
    {
        return Property(row, name) switch
        {
            { ValueKind: JsonValueKind.Object } value => value.EnumerateObject().Any(),
            { ValueKind: JsonValueKind.Array } value => value.GetArrayLength() > 0,
            _ => false
        };
    }
}
