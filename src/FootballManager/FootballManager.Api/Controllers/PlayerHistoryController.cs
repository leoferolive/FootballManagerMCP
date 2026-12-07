using Asp.Versioning;
using FootballManager.Api.Extensions;
using FootballManager.Api.Requests.History;
using FootballManager.Api.Responses.History;
using FootballManager.Application.Services;
using FootballManager.Domain.History;
using Mapster;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace FootballManager.Api.Controllers;

[ApiController]
[ApiVersion(Versions.V1)]
[Route("api/v{version:apiVersion}/[controller]")]
public class PlayerHistoryController(IPlayerHistoryService historyService) : ControllerBase
{
    /// <summary>
    /// The past seasons of players (newest first, by season and club) with their league career totals, a weighted average
    /// rating and its trend. The game has no xG, pressures or progressive passes for past seasons.
    /// </summary>
    [HttpGet]
    public async Task<Results<Ok<PlayerHistoryReportResponse>, ProblemHttpResult>> GetAsync(
        [FromQuery] PlayerHistoryRequest request,
        CancellationToken cancellationToken = default)
    {
        var result = await historyService.GetHistoryAsync(request.Players, request.Seasons, request.LeagueOnly, cancellationToken);
        return result.ToGetResult<PlayerHistoryReport, PlayerHistoryReportResponse>(report => report.Adapt<PlayerHistoryReportResponse>());
    }
}
