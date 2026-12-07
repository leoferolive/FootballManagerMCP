using Asp.Versioning;
using FootballManager.Api.Extensions;
using FootballManager.Api.PlanTokens;
using FootballManager.Api.Requests.Messages;
using FootballManager.Api.Responses.Messages;
using FootballManager.Application.Services;
using FootballManager.Domain.Messages;
using Mapster;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace FootballManager.Api.Controllers;

[ApiController]
[ApiVersion(Versions.V1)]
[Route("api/v{version:apiVersion}/[controller]")]
public class InboxController(IInboxService inboxService, PlanGuard plans) : ControllerBase
{
    /// <summary>The user's inbox, read live from the running game, newest first.</summary>
    /// <param name="unreadOnly">Only the unread messages.</param>
    /// <param name="limit">At most this many messages (1-100, 20 by default).</param>
    /// <param name="skip">Start after this many, for older pages.</param>
    /// <param name="includeArticles">Add the text of the press articles staff forward.</param>
    /// <param name="includeReplies">Add the answers the message open on the Messages screen in the game offers.</param>
    [HttpGet]
    public async Task<Results<Ok<InboxResponse>, ProblemHttpResult>> GetAsync(
        [FromQuery] bool unreadOnly = false,
        [FromQuery] int? limit = null,
        [FromQuery] int skip = 0,
        [FromQuery] bool includeArticles = false,
        [FromQuery] bool includeReplies = false,
        CancellationToken cancellationToken = default)
    {
        var result = await inboxService.GetInboxAsync(unreadOnly, limit, skip, includeArticles, includeReplies, cancellationToken);
        return result.ToGetResult<Inbox, InboxResponse>(inbox => inbox.Adapt<InboxResponse>());
    }

    /// <summary>
    /// Answers the message open on the Messages screen in the game with one of the answers its card offers, as the
    /// user's click would; only with apply=true and the planToken of the dry run.
    /// </summary>
    [HttpPost("reply")]
    public async Task<Results<Ok<MessageReplyResponse>, ProblemHttpResult>> ReplyAsync(
        [FromBody] ReplyToMessageRequest request,
        [FromQuery] bool apply = false,
        [FromQuery] string? planToken = null,
        CancellationToken cancellationToken = default)
    {
        var plan = await plans.OpenAsync(PlanTools.ReplyToMessage, PlanScope.Date, apply, planToken, request, cancellationToken);

        if (plan.Problem is { } problem)
        {
            return problem;
        }

        var result = await inboxService.ReplyAsync(request.MessageId, request.Option, apply, cancellationToken, plan.StepMatches);

        return result.ToGetResult<MessageReplyChange, MessageReplyResponse>(change =>
            plan.StampStep(change.Adapt<MessageReplyResponse>(), apply, change.Counts.Planned > 0 && !change.Failed, change.StepKey));
    }
}
