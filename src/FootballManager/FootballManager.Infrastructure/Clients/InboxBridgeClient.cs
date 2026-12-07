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

            return MessageCardReader.Read(card);
        }
        catch (GameRejectedException exception) when (exception.Message == InboxConstants.PluginPredatesMessageCard)
        {
            throw new GameIncompatibleException(exception.Message);
        }
    }

    public async Task<InboxMessage?> GetMessageAsync(int messageId, CancellationToken cancellationToken = default)
    {
        var inbox = await GetInboxAsync(false, 0, 40, false, cancellationToken);
        return inbox.Messages.FirstOrDefault(message => message.Id == messageId);
    }

    public async Task ReplyAsync(int messageId, MessageReplyOption option, CancellationToken cancellationToken = default)
    {
        await gameIds.GetForWriteAsync(WriteFeature.InboxReply, cancellationToken);

        try
        {
            await bridge.WriteAsync<JsonElement>(
                BridgeQuery.Write(InboxConstants.ReplyEndpoint,
                [
                    ("newsItemId", messageId.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                    ("responseId", option.ResponseId.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                    ("responseValue", option.ResponseValue.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                    ("actionId", option.ActionId.ToString(System.Globalization.CultureInfo.InvariantCulture))
                ]),
                cancellationToken, InboxConstants.PluginPredatesMessageCard);
        }
        catch (GameRejectedException exception) when (exception.Message == InboxConstants.PluginPredatesMessageCard)
        {
            throw new GameIncompatibleException(exception.Message);
        }
    }
}
