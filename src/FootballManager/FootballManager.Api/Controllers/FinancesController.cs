using Asp.Versioning;
using FootballManager.Api.Extensions;
using FootballManager.Api.Responses.Finances;
using FootballManager.Application.Services;
using FootballManager.Domain.Finances;
using Mapster;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace FootballManager.Api.Controllers;

[ApiController]
[ApiVersion(Versions.V1)]
[Route("api/v{version:apiVersion}/club/finances")]
public class FinancesController(IFinancesService financesService) : ControllerBase
{
    /// <summary>
    /// The user's club's finances, read live from the running game: transfer budget (initial, remaining when the game
    /// answers it), wage budget (remaining, spending, committed) and balance. Each value is the game's raw number
    /// (amount, pounds sterling: see rawUnit) and, where the game has one, its own text (display).
    /// </summary>
    /// <param name="includeDetails">
    /// Add this and last season's income and spending (lines with amount and share), debts (loans, instalments), the transfer clauses,
    /// the wages per squad status with the game's advised maximum, the projections and this season's transfer spending. Two more reads.
    /// </param>
    [HttpGet]
    public async Task<Results<Ok<ClubFinancesResponse>, ProblemHttpResult>> GetAsync(
        [FromQuery] bool includeDetails = false, CancellationToken cancellationToken = default)
    {
        var result = await financesService.GetFinancesAsync(includeDetails, cancellationToken);
        return result.ToGetResult<ClubFinances, ClubFinancesResponse>(finances => finances.Adapt<ClubFinancesResponse>());
    }
}
