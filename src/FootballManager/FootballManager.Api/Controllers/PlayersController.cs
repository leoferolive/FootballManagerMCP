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
public class PlayersController(IPlayerService playerService) : ControllerBase
{
    /// <summary>
    /// A single player's profile read live from the running game, respecting fog of war: what the user's scouts know of
    /// him, his public bio, career totals, injury, loan, interest, contract summary, and (for the user's own squad) the
    /// contract's bonuses and clauses.
    /// </summary>
    /// <param name="playerId">FM's unique id for the player.</param>
    /// <param name="includeAttributes">Include visible attributes (1-20, ranges or masked by scouting).</param>
    /// <param name="includeStats">Include this season's competitive numbers (goals, xG, xA, key passes, ...).</param>
    /// <param name="includeReport">Include the latest scout or coach report (pros, cons, expected fee/wage, interest).</param>
    /// <param name="includeHidden">Include hidden personality attributes and current/potential ability (masked without the In-Game Editor).</param>
    [HttpGet("{playerId:int}")]
    public async Task<Results<Ok<PlayerProfileResponse>, ProblemHttpResult>> GetAsync(
        int playerId,
        [FromQuery] bool includeAttributes = true,
        [FromQuery] bool includeStats = true,
        [FromQuery] bool includeReport = true,
        [FromQuery] bool includeHidden = false,
        CancellationToken cancellationToken = default)
    {
        var result = await playerService.GetPlayerAsync(
            playerId, includeAttributes, includeStats, includeReport, includeHidden, cancellationToken);

        return result.ToGetResult<PlayerProfile, PlayerProfileResponse>(profile => profile.Adapt<PlayerProfileResponse>());
    }
}
