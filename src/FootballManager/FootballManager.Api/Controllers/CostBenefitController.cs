using Asp.Versioning;
using FootballManager.Api.Extensions;
using FootballManager.Api.Requests.CostBenefit;
using FootballManager.Api.Responses.CostBenefit;
using FootballManager.Application.Services;
using FootballManager.Domain.CostBenefit;
using Mapster;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace FootballManager.Api.Controllers;

[ApiController]
[ApiVersion(Versions.V1)]
[Route("api/v{version:apiVersion}/squad/cost-benefit")]
public class CostBenefitController(ICostBenefitService costBenefitService) : ControllerBase
{
    /// <summary>
    /// The user's squad's performance (mean percentile against position-group peers) beside each player's wage, contract
    /// end and age. Ratios only: the raw money is pounds sterling, not the user's currency.
    /// </summary>
    [HttpGet]
    public async Task<Results<Ok<SquadCostBenefitResponse>, ProblemHttpResult>> GetAsync(
        [FromQuery] CostBenefitRequest request,
        CancellationToken cancellationToken = default)
    {
        var query = new CostBenefitQuery(request.Players, request.Competition, request.PositionGroup, request.MinMinutes, request.Metrics, request.Squad);
        var result = await costBenefitService.GetSquadCostBenefitAsync(query, cancellationToken);
        return result.ToGetResult<SquadCostBenefit, SquadCostBenefitResponse>(report => report.Adapt<SquadCostBenefitResponse>());
    }
}
