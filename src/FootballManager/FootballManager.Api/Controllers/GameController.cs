using Asp.Versioning;
using FootballManager.Api.Extensions;
using FootballManager.Api.PlanTokens;
using FootballManager.Api.Requests.Flow;
using FootballManager.Api.Responses.Flow;
using FootballManager.Application.Services;
using FootballManager.Domain.Flow;
using Mapster;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace FootballManager.Api.Controllers;

[ApiController]
[ApiVersion(Versions.V1)]
[Route("api/v{version:apiVersion}/game")]
public class GameController(IContinueGameService continueService, PlanGuard plans) : ControllerBase
{
    /// <summary>
    /// Advances the game by pressing Continue, as the user's clicks would, and stops at anything that needs attention:
    /// a new or answer-needing message, a state it doesn't know to be safe, the eve or day of the user's match (it never
    /// enters a match), the cap on clicks or the target date. Only with apply=true and the planToken of the dry run;
    /// advancing can't be undone without reloading the save.
    /// </summary>
    [HttpPost("continue")]
    public async Task<Results<Ok<ContinueGameResponse>, ProblemHttpResult>> ContinueAsync(
        [FromBody] ContinueGameRequest request,
        [FromQuery] bool apply = false,
        [FromQuery] string? planToken = null,
        CancellationToken cancellationToken = default)
    {
        var plan = await plans.OpenAsync(PlanTools.ContinueGame, PlanScope.Date, apply, planToken, request, cancellationToken);

        if (plan.Problem is { } problem)
        {
            return problem;
        }

        var result = await continueService.ContinueAsync(
            request.Until, request.Date, request.MaxPresses, apply, cancellationToken, plan.StepMatches);

        return result.ToGetResult<ContinueRun, ContinueGameResponse>(run =>
            plan.StampStep(run.Adapt<ContinueGameResponse>(), apply, run.Counts.Planned > 0, run.StepKey));
    }
}
