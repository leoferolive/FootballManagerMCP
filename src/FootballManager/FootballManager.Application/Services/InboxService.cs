using System.Globalization;
using FluentResults;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Domain.Messages;
using Microsoft.Extensions.Logging;

namespace FootballManager.Application.Services;

public interface IInboxService
{
    /// <summary>
    /// A page of the user's inbox, newest first. With <paramref name="includeReplies"/>, the message open in the game
    /// carries the answers its card offers.
    /// </summary>
    Task<Result<Inbox>> GetInboxAsync(
        bool unreadOnly = false, int? limit = null, int skip = 0, bool includeArticles = false, bool includeReplies = false,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Answers a message with one of the answers its card offers, through the card open in the game as the user's
    /// click would. The message must be the one open on the Messages screen. Only when <paramref name="apply"/> is set.
    /// </summary>
    /// <param name="option">The answer's index (a number) or its exact label.</param>
    /// <param name="planMatches">
    /// With a plan token: tells whether the step planned now (message, answer, its numbers and the card) is the one the
    /// dry run showed; when not, nothing is sent and the result fails with <see cref="PlanChangedError"/>.
    /// </param>
    Task<Result<MessageReplyChange>> ReplyAsync(
        int messageId, string option, bool apply, CancellationToken cancellationToken = default, Func<string, bool>? planMatches = null);
}

// A message's answers aren't part of the message in the game's data: the Messages screen builds them for the card it
// opens, so they can only be read (and sent) for the message open there. A dry run reads them and says what would be
// sent; nothing is written without apply.
public class InboxService(IInboxGameClient gameClient, ILogger<InboxService>? logger = null, TimeSpan? statePoll = null) : IInboxService
{
    public const int DefaultLimit = 20;
    public const int MaxLimit = 100;

    // The message shows the answer a frame or more after it's sent.
    private const int StateChecks = 5;
    private readonly TimeSpan _statePoll = statePoll ?? TimeSpan.FromMilliseconds(300);

    public async Task<Result<Inbox>> GetInboxAsync(
        bool unreadOnly = false, int? limit = null, int skip = 0, bool includeArticles = false, bool includeReplies = false,
        CancellationToken cancellationToken = default)
    {
        if (limit is < 1 or > MaxLimit)
        {
            return Result.Fail<Inbox>(new ValidationError("limit", [$"The limit runs 1 to {MaxLimit}."]));
        }

        if (skip < 0)
        {
            return Result.Fail<Inbox>(new ValidationError("skip", ["Skip can't be negative."]));
        }

        try
        {
            var inbox = await gameClient.GetInboxAsync(unreadOnly, skip, limit ?? DefaultLimit, includeArticles, cancellationToken);

            if (includeReplies)
            {
                await AddRepliesAsync(inbox, cancellationToken);
            }

            return Result.Ok(inbox);
        }
        catch (GameUnavailableException exception)
        {
            return Result.Fail<Inbox>(new GameUnavailableError(exception.Message));
        }
    }

    // The open message's card, put on its message when the page holds it; else said in a warning.
    private async Task AddRepliesAsync(Inbox inbox, CancellationToken cancellationToken)
    {
        var warnings = inbox.Warnings ?? [];

        try
        {
            if (await gameClient.GetOpenMessageCardAsync(cancellationToken) is not { } card)
            {
                warnings.Add("includeReplies: no message is open on the Messages screen in the game, and the answers a message offers " +
                             "exist only for the open one. Open the message in the game, then ask again.");
            }
            else if (card.Problem is not null)
            {
                warnings.Add($"includeReplies: {card.Problem}");
            }
            else if (inbox.Messages.FirstOrDefault(message => message.Id == card.MessageId) is { } message)
            {
                message.IsOpen = true;
                message.ReplyOptions = card.Options;

                if (card.Note is not null)
                {
                    warnings.Add($"includeReplies: {card.Note}");
                }
            }
            else
            {
                warnings.Add($"includeReplies: the message open in the game ({card.MessageId}) isn't on this page; its answers: " +
                             string.Join("; ", card.Options.Select(option => $"{option.Index}: {option.Label}")) + ".");
            }
        }
        catch (GameIncompatibleException exception)
        {
            warnings.Add($"includeReplies: {exception.Message}");
        }

        inbox.Warnings = warnings.Count > 0 ? warnings : null;
    }

    public async Task<Result<MessageReplyChange>> ReplyAsync(
        int messageId, string option, bool apply, CancellationToken cancellationToken = default, Func<string, bool>? planMatches = null)
    {
        if (messageId <= 0)
        {
            return Result.Fail<MessageReplyChange>(new ValidationError("messageId", ["Give the message's id, from get_inbox."]));
        }

        if (string.IsNullOrWhiteSpace(option))
        {
            return Result.Fail<MessageReplyChange>(new ValidationError("option", ["Name the answer: its index or its exact label, from get_inbox with includeReplies."]));
        }

        try
        {
            var card = await gameClient.GetOpenMessageCardAsync(cancellationToken);

            if (card is null)
            {
                return Result.Fail<MessageReplyChange>(new ValidationError("messageId",
                    [$"No message is open on the Messages screen in the game, and a message's answers exist only while it's open. Ask the user to open message {messageId} in the game, then try again. Nothing was sent."]));
            }

            if (card.Problem is not null)
            {
                return Result.Fail<MessageReplyChange>(new ValidationError("messageId", [$"{card.Problem} Nothing was sent."]));
            }

            if (card.MessageId != messageId)
            {
                return Result.Fail<MessageReplyChange>(new ValidationError("messageId",
                    [$"The message open in the game is {card.MessageId}, not {messageId}. Ask the user to open message {messageId} in the game, then try again. Nothing was sent."]));
            }

            if (Pick(card.Options, option.Trim()) is not { } chosen)
            {
                return Result.Fail<MessageReplyChange>(new ValidationError("option",
                    [$"The card offers no answer '{option.Trim()}'. Its answers: {Describe(card.Options)}. Nothing was sent."]));
            }

            if (chosen.IsDisabled)
            {
                return Result.Fail<MessageReplyChange>(new ValidationError("option",
                    [$"The game greys out '{chosen.Label}' now, so it can't be picked. Its answers: {Describe(card.Options)}. Nothing was sent."]));
            }

            if (!chosen.IsSupported)
            {
                return Result.Fail<MessageReplyChange>(new ValidationError("option",
                    [$"'{chosen.Label}' isn't supported yet: {chosen.NotSupported}. Tell the user to answer it in the game. Its answers: {Describe(card.Options)}. Nothing was sent."]));
            }

            var message = await gameClient.GetMessageAsync(messageId, cancellationToken);

            if (message is null)
            {
                return Result.Fail<MessageReplyChange>(new ValidationError("messageId",
                    [$"Message {messageId} isn't among the newest messages the tool can read, so its state can't be checked. Nothing was sent."]));
            }

            if (message.CanReply is false)
            {
                return Result.Fail<MessageReplyChange>(new ValidationError("messageId",
                    [$"The game doesn't take an answer to message {messageId} now (canReply is false)" +
                     (message.HasReplied ? ": it was answered already" : "") + ". Nothing was sent."]));
            }

            chosen.CardId = card.CardId;

            var change = new MessageReplyChange
            {
                Applied = apply,
                MessageId = messageId,
                Title = message.Title,
                Chosen = chosen,
                Options = card.Options,
                HasReplied = message.HasReplied,
                LatestResponse = message.LatestResponse,
                StepKey = $"{messageId}:{chosen.Label}|{chosen.ResponseId}|{chosen.ResponseValue}|{chosen.ActionId}|{card.CardId}"
            };

            if (!apply)
            {
                change.WirePlan = await gameClient.PlanReplyAsync(messageId, chosen, cancellationToken);
                return Result.Ok(change);
            }

            if (planMatches is not null && !planMatches(change.StepKey))
            {
                return Result.Fail<MessageReplyChange>(new PlanChangedError(
                    "The answer, the numbers it sends or the card open in the game changed since the dry run. " +
                    "Nothing was sent: run the dry run again and show the user the new plan."));
            }

            cancellationToken.ThrowIfCancellationRequested();
            await SendAsync(change, message, cancellationToken);

            return Result.Ok(change);
        }
        catch (GameUnavailableException exception)
        {
            return Result.Fail<MessageReplyChange>(new GameUnavailableError(exception.Message));
        }
        catch (GameRejectedException exception)
        {
            return Result.Fail<MessageReplyChange>(new ValidationError("game", [exception.Message]));
        }
    }

    private async Task SendAsync(MessageReplyChange change, InboxMessage? before, CancellationToken cancellationToken)
    {
        try
        {
            await gameClient.ReplyAsync(change.MessageId, change.Chosen, CancellationToken.None);
        }
        catch (GameRejectedException exception)
        {
            change.Failed = true;
            change.Notes.Add($"The game refused the answer: {exception.Message} Nothing was sent.");
            return;
        }
        catch (GameUnavailableException exception)
        {
            change.Unknown = true;
            change.Notes.Add($"The answer may have been sent, but the game stopped answering ({exception.Message}). Check the message in the game before trying again.");
            return;
        }

        // The write went through; only reading the message can fail now, and that is no reason to call it failed.
        try
        {
            for (var check = 0; check < StateChecks; check++)
            {
                var now = await gameClient.GetMessageAsync(change.MessageId, CancellationToken.None);

                if (now is { HasReplied: true } && (before is not { HasReplied: true } || now.LatestResponse != before.LatestResponse))
                {
                    change.Done = true;
                    change.HasReplied = true;
                    change.LatestResponse = now.LatestResponse;
                    break;
                }

                await Task.Delay(_statePoll, CancellationToken.None);
            }
        }
        catch (GameUnavailableException exception)
        {
            change.Notes.Add($"The answer was sent, but the game stopped answering when reading the message back ({exception.Message}).");
        }

        if (!change.Done)
        {
            change.Unknown = true;
            change.Notes.Add("The game doesn't show the message as answered yet: check it in the game. If its answer opened a dialog or a panel, finish it there.");
        }

        if (cancellationToken.IsCancellationRequested)
        {
            CancelledWrites.Log(logger, "reply_to_message", change.Summary, [$"{change.MessageId}: {change.Chosen.Label}"], change.Notes);
        }
    }

    // A number picks by index, any other text by its exact label (case and surrounding spaces aside).
    private static MessageReplyOption? Pick(List<MessageReplyOption> options, string option)
    {
        if (int.TryParse(option, NumberStyles.None, CultureInfo.InvariantCulture, out var index))
        {
            return options.FirstOrDefault(candidate => candidate.Index == index);
        }

        var matches = options.Where(candidate => string.Equals(candidate.Label.Trim(), option, StringComparison.OrdinalIgnoreCase)).ToList();

        return matches.Count == 1 ? matches[0] : null;
    }

    private static string Describe(List<MessageReplyOption> options)
    {
        return options.Count == 0 ? "none" : string.Join("; ", options.Select(option => $"{option.Index}: {option.Label}"));
    }
}
