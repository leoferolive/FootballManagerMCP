using Asp.Versioning;
using FootballManager.Api.Extensions;
using FootballManager.Api.PlanTokens;
using FootballManager.Api.Requests.Trials;
using FootballManager.Api.Responses.Trials;
using FootballManager.Application.Services;
using FootballManager.Domain.Scouting;
using Mapster;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace FootballManager.Api.Controllers;

[ApiController]
[ApiVersion(Versions.V1)]
[Route("api/v{version:apiVersion}/[controller]")]
public class TrialsController(ITrialsService trialsService, PlanGuard plans) : ControllerBase
{
    /// <summary>
    /// Offers each player a trial at the user's club, of 1 to 4 weeks, through his own menu in the game; only with
    /// apply=true and the planToken of the dry run (its count of players, expectedPlayers, is then optional).
    /// </summary>
    [HttpPost]
    public async Task<Results<Ok<TrialChangesResponse>, ProblemHttpResult>> OfferAsync(
        [FromBody] OfferTrialsRequest request,
        [FromQuery] bool apply = false,
        [FromQuery] string? planToken = null,
        CancellationToken cancellationToken = default)
    {
        var plan = await plans.OpenAsync(PlanTools.OfferTrials, PlanScope.Date, apply, planToken, request, cancellationToken);

        if (plan.Problem is { } problem)
        {
            return problem;
        }

        var result = await trialsService.OfferAsync(
            request.PlayerIds, request.Weeks, plan.Count ?? request.ExpectedPlayers, apply, cancellationToken, plan.PlayersMatch);

        return result.ToGetResult<TrialChanges, TrialChangesResponse>(c =>
        {
            var response = c.Adapt<TrialChangesResponse>();
            return plan.Stamp(response, apply, response.Counts, c.Players.Select(player => new PlannedPlayer(player.PlayerId, player.Action)));
        });
    }

    /// <summary>
    /// Ends the trial of each player on trial at the club, and withdraws the offer to each player who hasn't answered
    /// it yet, through his own menu in the game; only with apply=true and the planToken of the dry run (its count of
    /// players, expectedPlayers, is then optional).
    /// </summary>
    [HttpPost("end")]
    public async Task<Results<Ok<TrialChangesResponse>, ProblemHttpResult>> EndAsync(
        [FromBody] EndTrialsRequest request,
        [FromQuery] bool apply = false,
        [FromQuery] string? planToken = null,
        CancellationToken cancellationToken = default)
    {
        var plan = await plans.OpenAsync(PlanTools.EndTrials, PlanScope.Date, apply, planToken, request, cancellationToken);

        if (plan.Problem is { } problem)
        {
            return problem;
        }

        var result = await trialsService.EndAsync(
            request.PlayerIds, plan.Count ?? request.ExpectedPlayers, apply, cancellationToken, plan.PlayersMatch);

        return result.ToGetResult<TrialChanges, TrialChangesResponse>(c =>
        {
            var response = c.Adapt<TrialChangesResponse>();
            return plan.Stamp(response, apply, response.Counts, c.Players.Select(player => new PlannedPlayer(player.PlayerId, player.Action)));
        });
    }
}
