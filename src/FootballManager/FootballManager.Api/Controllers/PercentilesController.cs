using Asp.Versioning;
using FootballManager.Api.Extensions;
using FootballManager.Api.Requests.Percentiles;
using FootballManager.Api.Responses.Percentiles;
using FootballManager.Application.Services;
using FootballManager.Domain.Percentiles;
using Mapster;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace FootballManager.Api.Controllers;

[ApiController]
[ApiVersion(Versions.V1)]
[Route("api/v{version:apiVersion}/[controller]")]
public class PercentilesController(IPercentilesService percentilesService) : ControllerBase
{
    /// <summary>
    /// Players ranked in each stat against the players of their position group in a competition (all its clubs' squads,
    /// read live and kept for the game date), with composites. Percentiles are 0-100 with higher always better.
    /// </summary>
    [HttpGet]
    public async Task<Results<Ok<PercentileReportResponse>, ProblemHttpResult>> GetAsync(
        [FromQuery] PercentilesRequest request,
        CancellationToken cancellationToken = default)
    {
        var query = new PercentilesQuery(
            request.Players, request.Competition, request.PositionGroup, request.MinMinutes, request.Metrics, request.Composites, request.Refresh, request.Squad);

        var result = await percentilesService.GetPercentilesAsync(query, cancellationToken);
        return result.ToGetResult<PercentileReport, PercentileReportResponse>(report => report.Adapt<PercentileReportResponse>());
    }
}
