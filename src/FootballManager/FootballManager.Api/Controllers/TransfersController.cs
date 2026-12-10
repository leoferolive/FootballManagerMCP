using Asp.Versioning;
using FootballManager.Api.Extensions;
using FootballManager.Api.Responses.Transfers;
using FootballManager.Application.Services;
using FootballManager.Domain.Transfers;
using Mapster;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace FootballManager.Api.Controllers;

[ApiController]
[ApiVersion(Versions.V1)]
[Route("api/v{version:apiVersion}/transfers")]
public class TransfersController(ITransferStatusService transferStatusService) : ControllerBase
{
    /// <summary>
    /// The club's transfer negotiations and the squad's transfer situation, read live from the running game; it changes nothing.
    /// incomingOffers are the formal offers other clubs have on the user's players, interests the clubs that only show interest,
    /// listed the players listed for transfer or loan, expiringContracts the contracts ending within a number of months (with
    /// whether a renewal can be offered) and outgoingOffers the offers the user made. Fees are {amount, display}: display is the
    /// game's text; amount, when the game sends one, is a raw number in pounds sterling (checked live for offer fees; a loan's is per
    /// week: see rawUnit).
    /// </summary>
    /// <param name="expiringWithinMonths">List the contracts that end in this many months or fewer (0-120, 6 by default).</param>
    [HttpGet("status")]
    public async Task<Results<Ok<TransferStatusResponse>, ProblemHttpResult>> GetStatusAsync(
        [FromQuery] int expiringWithinMonths = TransferStatusService.DefaultExpiringMonths,
        CancellationToken cancellationToken = default)
    {
        var result = await transferStatusService.GetTransferStatusAsync(expiringWithinMonths, cancellationToken);
        return result.ToGetResult<TransferStatusReport, TransferStatusResponse>(report => report.Adapt<TransferStatusResponse>());
    }
}
