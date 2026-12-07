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
[Route("api/v{version:apiVersion}/match/live")]
public class LiveMatchController(ILiveMatchService liveMatchService) : ControllerBase
{
    /// <summary>
    /// The match being played now, read live from the match screen: score, clock and period, the context, both sides'
    /// players (on the pitch or the bench, condition, rating, goals, assists, cards, when they came on or off, their numbers)
    /// and each team's numbers summed from its players'. With no match in progress it answers 200 with inMatch false.
    /// Poll no more than once every 10-15 seconds.
    /// </summary>
    /// <param name="includePlayers">False leaves out the players, for a light poll of score, clock and team numbers.</param>
    [HttpGet]
    public async Task<Results<Ok<LiveMatchResponse>, ProblemHttpResult>> GetAsync(
        [FromQuery] bool includePlayers = true,
        CancellationToken cancellationToken = default)
    {
        var result = await liveMatchService.GetLiveMatchAsync(includePlayers, cancellationToken);
        return result.ToGetResult<LiveMatch, LiveMatchResponse>(match => match.Adapt<LiveMatchResponse>());
    }
}
