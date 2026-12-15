using System.Globalization;
using System.Text.Json;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.Services;
using FootballManager.Domain.Messages;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos.Messages;
using Mapster;

namespace FootballManager.Infrastructure.Clients;

// Reads the user's inbox through the plugin, a page at a time, as the portal lists it.
internal sealed class InboxBridgeClient(GameBridge bridge, GameIds gameIds) : IInboxGameClient
{
    public async Task<Inbox> GetInboxAsync(
        bool unreadOnly, int skip, int take, bool includeArticles, CancellationToken cancellationToken = default)
    {
        var list = unreadOnly
            ? BridgeQuery.FromHuman().List(InboxConstants.UnreadMessages)
            : BridgeQuery.FromHuman()
                .List(InboxConstants.Messages)
                .Context(InboxConstants.Tab, InboxConstants.AllMessagesTab)
                .Context(InboxConstants.SearchText, string.Empty);

        var paths = includeArticles ? [.. InboxConstants.MessageProperties, InboxConstants.Article] : InboxConstants.MessageProperties;

        // A message without a sender (a news round-up) or a source (one not forwarded) leaves those out.
        var messages = bridge.GetListAsync<BridgeInboxMessageDto>(
            list.WithHumanAndTeam().Skip(skip).Take(take).Props(paths), cancellationToken, gapsExpected: true);
        var unread = bridge.GetRecordAsync<BridgeUnreadCountDto>(
            BridgeQuery.FromHuman().WithHumanAndTeam().Props([InboxConstants.UnreadCount]), cancellationToken);

        await Task.WhenAll(messages, unread);

        var page = await messages;

        // A message always has a title: rows without one are the game answering while it processes.
        var identity = await ListIdentity.RequireNamedAsync(
            bridge, page.Items, "messages", tolerateSome: true, InboxConstants.Title,
            message => message.Title, (message, title) => message.Title = title, message => message.Id, "message", cancellationToken,
            missing: "a title");
        var warnings = ListIdentity.Warnings(identity, "message");

        return new Inbox
        {
            Total = page.Total ?? page.Count,
            Unread = (await unread).Values.Unread,
            Messages = identity.Kept.Select(message => message.Values).ToList().Adapt<List<InboxMessage>>(),
            Warnings = warnings.Count > 0 ? warnings : null
        };
    }

    public async Task<OpenMessageCard?> GetOpenMessageCardAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var card = await bridge.GetJsonAsync<JsonElement>(
                $"{InboxConstants.CardEndpoint}?timeoutMs={StatusConstants.WriteCheckTimeoutMs}", cancellationToken, InboxConstants.PluginPredatesMessageCard);

            var replyEvent = (await gameIds.GetAsync(cancellationToken)).ValueOf(InboxConstants.ReplyEvent, 0);

            var read = MessageCardReader.Read(card, replyEvent);

            if (read is { Problem: null } && replyEvent == 0 && read.Options.Count > 0)
            {
                read.Note = "The game's number for the reply event couldn't be resolved, so each answer's kind is only read from its " +
                            "flags: an answer that really sends a reply shows as Other.";
            }

            return read;
        }
        catch (GameRejectedException exception) when (exception.Message == InboxConstants.PluginPredatesMessageCard)
        {
            throw new GameIncompatibleException(exception.Message);
        }
    }

    // A few pages of the newest messages: the one answered is among them (it was just opened), and a message that
    // isn't is reported as not found rather than assumed.
    private const int PageSize = 40;
    private const int MaxPages = 5;

    public async Task<InboxMessage?> GetMessageAsync(int messageId, CancellationToken cancellationToken = default)
    {
        for (var page = 0; page < MaxPages; page++)
        {
            var inbox = await GetInboxAsync(false, page * PageSize, PageSize, false, cancellationToken);

            if (inbox.Messages.FirstOrDefault(message => message.Id == messageId) is { } found)
            {
                return found;
            }

            if ((page + 1) * PageSize >= inbox.Total)
            {
                break;
            }
        }

        return null;
    }

    public async Task<JsonElement?> PlanReplyAsync(int messageId, MessageReplyOption option, CancellationToken cancellationToken = default)
    {
        try
        {
            return await bridge.GetJsonAsync<JsonElement>(ReplyPath(messageId, option, dryRun: true), cancellationToken, InboxConstants.PluginPredatesMessageCard, rejectionThrows: true);
        }
        catch (GameRejectedException exception) when (exception.Message == InboxConstants.PluginPredatesMessageCard)
        {
            throw new GameIncompatibleException(exception.Message);
        }
    }

    private static string ReplyPath(int messageId, MessageReplyOption option, bool dryRun)
    {
        List<(string Name, string Value)> parameters =
        [
            ("newsItemId", messageId.ToString(CultureInfo.InvariantCulture)),
            ("responseId", option.ResponseId.ToString(CultureInfo.InvariantCulture)),
            ("responseValue", option.ResponseValue.ToString(CultureInfo.InvariantCulture)),
            ("actionId", option.ActionId.ToString(CultureInfo.InvariantCulture))
        ];

        if (option.CardId.Length > 0)
        {
            parameters.Add(("cardId", option.CardId));
        }

        if (dryRun)
        {
            parameters.Add(("dryRun", "true"));
        }

        return BridgeQuery.Write(InboxConstants.ReplyEndpoint, parameters);
    }

    public async Task ReplyAsync(int messageId, MessageReplyOption option, CancellationToken cancellationToken = default)
    {
        await gameIds.GetForWriteAsync(WriteFeature.InboxReply, cancellationToken);

        try
        {
            await bridge.WriteAsync<JsonElement>(ReplyPath(messageId, option, dryRun: false), cancellationToken, InboxConstants.PluginPredatesMessageCard);
        }
        catch (GameRejectedException exception) when (exception.Message == InboxConstants.PluginPredatesMessageCard)
        {
            throw new GameIncompatibleException(exception.Message);
        }
    }
}
