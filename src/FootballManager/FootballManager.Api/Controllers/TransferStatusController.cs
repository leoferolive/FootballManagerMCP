using Asp.Versioning;
using FootballManager.Api.Extensions;
using FootballManager.Api.PlanTokens;
using FootballManager.Api.Requests.Transfers;
using FootballManager.Api.Responses.Transfers;
using FootballManager.Application.Services;
using FootballManager.Domain.Scouting;
using FootballManager.Domain.Transfers;
using Mapster;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace FootballManager.Api.Controllers;

[ApiController]
[ApiVersion(Versions.V1)]
[Route("api/v{version:apiVersion}/transfers/status")]
public class TransferStatusController(ITransferStatusEditingService editing, PlanGuard plans) : ControllerBase
{
    /// <summary>
    /// Lists or unlists squad players for transfer and/or loan, through each player's own menu in the game; only with
    /// apply=true and the planToken of the dry run (its count of players, expectedPlayers, is then optional). The asking
    /// price and the offer options (which can accept offers by themselves) are not touched.
    /// </summary>
    [HttpPost]
    public async Task<Results<Ok<TransferStatusChangesResponse>, ProblemHttpResult>> SetAsync(
        [FromBody] SetTransferStatusRequest request,
        [FromQuery] bool apply = false,
        [FromQuery] string? planToken = null,
        CancellationToken cancellationToken = default)
    {
        var plan = await plans.OpenAsync(PlanTools.SetTransferStatus, PlanScope.Date, apply, planToken, request, cancellationToken);

        if (plan.Problem is { } problem)
        {
            return problem;
        }

        var result = await editing.SetAsync(
            request.PlayerIds, request.TransferStatus, request.LoanStatus, plan.Count ?? request.ExpectedPlayers, apply,
            cancellationToken, plan.PlayersMatch);

        return result.ToGetResult<TransferStatusChanges, TransferStatusChangesResponse>(c =>
        {
            var response = c.Adapt<TransferStatusChangesResponse>();
            return plan.Stamp(response, apply, response.Counts, c.Players.Select(player => new PlannedPlayer(player.PlayerId, PlayerMenuAction.SetTransferStatus)));
        });
    }
}
