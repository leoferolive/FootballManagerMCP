using Asp.Versioning;
using FootballManager.Api.Extensions;
using FootballManager.Api.Responses.Tactics;
using FootballManager.Application.Services;
using FootballManager.Domain.Tactics;
using Mapster;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace FootballManager.Api.Controllers;

[ApiController]
[ApiVersion(Versions.V1)]
[Route("api/v{version:apiVersion}/tactics/squad-depth")]
public class SquadDepthController(ISquadDepthService depthService) : ControllerBase
{
    /// <summary>
    /// Depth chart for one tactic slot: every lineup position and role with its top-rated squad candidates, their
    /// condition and next-match availability. Active slots include both phases; inactive slots the in-possession one only.
    /// </summary>
    /// <param name="slot">Tactic slot (1-3). The active slot when left out.</param>
    /// <param name="top">How many candidates to return per position and role, best first (1-40).</param>
    [HttpGet]
    public async Task<Results<Ok<SquadDepthResponse>, ProblemHttpResult>> GetAsync(
        [FromQuery] int? slot = null,
        [FromQuery] int top = SquadDepthService.DefaultDepthPlayers,
        CancellationToken cancellationToken = default)
    {
        var result = await depthService.GetSquadDepthAsync(slot, top, cancellationToken);
        return result.ToGetResult<SquadDepth, SquadDepthResponse>(depth => depth.Adapt<SquadDepthResponse>());
    }
}
