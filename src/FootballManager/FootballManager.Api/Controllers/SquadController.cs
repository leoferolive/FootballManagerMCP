using Asp.Versioning;
using FootballManager.Api.Extensions;
using FootballManager.Api.Responses.Players;
using FootballManager.Application.Services;
using FootballManager.Domain.Players;
using Mapster;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace FootballManager.Api.Controllers;

[ApiController]
[ApiVersion(Versions.V1)]
[Route("api/v{version:apiVersion}/[controller]")]
public class SquadController(ISquadService squadService) : ControllerBase
{
    /// <summary>The user's first-team squad, read live from the running game.</summary>
    /// <param name="includeAttributes">Add each player's visible attributes.</param>
    /// <param name="includeHidden">Add hidden attributes and current/potential ability (masked without the In-Game Editor).</param>
    /// <param name="includeStats">Add each player's numbers this season (goals, xG, key passes, ...).</param>
    /// <param name="statGroups">
    /// Add each player's numbers for these groups (repeat the parameter): shooting, creating, passing, defending,
    /// pressing, aerial, physical, goalkeeping. Per 90 minutes, with "usage" (appearances, minutes, whether the game
    /// tracked him in detail) always added; under 90 minutes there's only "usage".
    /// </param>
    [HttpGet]
    public async Task<Results<Ok<SquadResponse>, ProblemHttpResult>> GetAsync(
        [FromQuery] bool includeAttributes = false,
        [FromQuery] bool includeHidden = false,
        [FromQuery] bool includeStats = false,
        [FromQuery] List<string>? statGroups = null,
        CancellationToken cancellationToken = default)
    {
        var result = await squadService.GetSquadAsync(includeAttributes, includeHidden, includeStats, statGroups, cancellationToken);
        return result.ToGetResult<Squad, SquadResponse>(s => s.Adapt<SquadResponse>());
    }
}
