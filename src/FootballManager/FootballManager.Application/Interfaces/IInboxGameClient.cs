using FootballManager.Domain.Messages;

namespace FootballManager.Application.Interfaces;

/// <summary>
/// Reads the user's inbox in the running game, and answers its messages. Throws
/// <see cref="Exceptions.GameUnavailableException"/> when the game can't be reached.
/// </summary>
public interface IInboxGameClient
{
    /// <summary>
    /// The messages from <paramref name="skip"/> on, at most <paramref name="take"/>: the whole inbox, or only the
    /// unread messages. A forwarded article's text comes only with <paramref name="includeArticles"/>.
    /// </summary>
    Task<Inbox> GetInboxAsync(bool unreadOnly, int skip, int take, bool includeArticles, CancellationToken cancellationToken = default);

    /// <summary>
    /// The message open on the Messages screen and the answers its card offers, or null when none is open. Throws
    /// <see cref="Exceptions.GameIncompatibleException"/> when the plugin in the game doesn't have the endpoint.
    /// </summary>
    Task<OpenMessageCard?> GetOpenMessageCardAsync(CancellationToken cancellationToken = default);

    /// <summary>One message as the inbox lists it now, or null when it isn't among the newest the client reads.</summary>
    Task<InboxMessage?> GetMessageAsync(int messageId, CancellationToken cancellationToken = default);

    /// <summary>The plugin's description of the event it would send for the answer (a dry run: nothing is sent).</summary>
    Task<System.Text.Json.JsonElement?> PlanReplyAsync(int messageId, MessageReplyOption option, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sends the answer to the open card of the message. Throws <see cref="Exceptions.GameRejectedException"/> when
    /// the game or the plugin refuses it (another message open, a write not allowed now).
    /// </summary>
    Task ReplyAsync(int messageId, MessageReplyOption option, CancellationToken cancellationToken = default);
}
