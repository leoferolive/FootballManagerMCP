using Asp.Versioning;
using FootballManager.Api.Extensions;
using FootballManager.Api.Responses.Promises;
using FootballManager.Application.Services;
using FootballManager.Domain.Promises;
using Mapster;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace FootballManager.Api.Controllers;

[ApiController]
[ApiVersion(Versions.V1)]
[Route("api/v{version:apiVersion}/club/promises")]
public class PromisesController(IPromisesService promisesService) : ControllerBase
{
    /// <summary>
    /// The promises the user's manager has made (to players, to managers lending a player, to the board) with deadline and
    /// status, and the squad players' concerns, read live from the running game. Reads only.
    /// </summary>
    /// <param name="includeCompleted">Also the promises the game lists as completed (active=false).</param>
    /// <param name="includeConcerns">Also each squad player's concerns (one game read of the whole squad); on by default.</param>
    [HttpGet]
    public async Task<Results<Ok<PromiseReportResponse>, ProblemHttpResult>> GetAsync(
        [FromQuery] bool includeCompleted = false,
        [FromQuery] bool includeConcerns = true,
        CancellationToken cancellationToken = default)
    {
        var result = await promisesService.GetPromisesAsync(includeCompleted, includeConcerns, cancellationToken);
        return result.ToGetResult<PromiseReport, PromiseReportResponse>(report => report.Adapt<PromiseReportResponse>());
    }
}
