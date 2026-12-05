using Asp.Versioning;
using FootballManager.Api.Extensions;
using FootballManager.Api.Responses.Matches;
using FootballManager.Application.Services;
using FootballManager.Domain.Matches;
using Mapster;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace FootballManager.Api.Controllers;

[ApiController]
[ApiVersion(Versions.V1)]
[Route("api/v{version:apiVersion}/[controller]")]
public class MatchesController(IMatchesService matchesService) : ControllerBase
{
    /// <summary>
    /// The user's season so far, read live from the running game: the record over competitive matches (overall, home
    /// and away), every match played and the next few.
    /// </summary>
    /// <param name="includeFriendlies">List friendlies among the matches played (they never count in the record).</param>
    /// <param name="last">Only the N most recent of the matches played (after the other filters).</param>
    /// <param name="competition">Only matches of this competition, by the name the game writes (accents and case ignored; a unique part will do).</param>
    /// <param name="from">Only matches on or after this date, yyyy-MM-dd.</param>
    /// <param name="to">Only matches on or before this date, yyyy-MM-dd.</param>
    /// <param name="includeUpcoming">False leaves the next fixtures out.</param>
    [HttpGet]
    public async Task<Results<Ok<SeasonMatchesResponse>, ProblemHttpResult>> GetAsync(
        [FromQuery] bool includeFriendlies = false,
        [FromQuery] int? last = null,
        [FromQuery] string? competition = null,
        [FromQuery] string? from = null,
        [FromQuery] string? to = null,
        [FromQuery] bool includeUpcoming = true,
        CancellationToken cancellationToken = default)
    {
        var result = await matchesService.GetMatchesAsync(includeFriendlies, last, competition, from, to, includeUpcoming, cancellationToken);
        return result.ToGetResult<SeasonMatches, SeasonMatchesResponse>(m => m.Adapt<SeasonMatchesResponse>());
    }

    /// <summary>One match in depth: both teams' numbers, the goals, and the user's players with positions, roles and stats.</summary>
    /// <param name="date">The match date, yyyy-MM-dd.</param>
    [HttpGet("{date}")]
    public async Task<Results<Ok<MatchDetailResponse>, ProblemHttpResult>> GetMatchAsync(
        string date,
        CancellationToken cancellationToken = default)
    {
        var result = await matchesService.GetMatchAsync(date, cancellationToken);
        return result.ToGetResult<MatchDetail, MatchDetailResponse>(m => m.Adapt<MatchDetailResponse>());
    }
}
