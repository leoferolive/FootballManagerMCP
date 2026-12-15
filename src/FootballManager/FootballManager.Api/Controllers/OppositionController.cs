using Asp.Versioning;
using FootballManager.Api.Extensions;
using FootballManager.Api.Responses.Teams;
using FootballManager.Application.Services;
using FootballManager.Domain.Teams;
using Mapster;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace FootballManager.Api.Controllers;

[ApiController]
[ApiVersion(Versions.V1)]
[Route("api/v{version:apiVersion}/[controller]")]
public class OppositionController(IOppositionService oppositionService) : ControllerBase
{
    /// <summary>
    /// The opposition report of a team, read live from the running game: scout, the game's assessment of the next meeting,
    /// key player, strengths and weaknesses (from the user's scouting), injured players with their return, and suspensions
    /// in every competition. Reads only.
    /// </summary>
    /// <param name="team">The team's name as the game writes it (any case, accents optional), or its FM id.</param>
    /// <param name="include">Optional sections (repeat the parameter or separate them with commas): expectedLineup, tactics, formations, goalAnalysis.</param>
    [HttpGet("{team}")]
    public async Task<Results<Ok<OppositionReportResponse>, ProblemHttpResult>> GetAsync(
        string team, [FromQuery] List<string>? include = null, CancellationToken cancellationToken = default)
    {
        var result = await oppositionService.GetReportAsync(team, include, cancellationToken);
        return result.ToGetResult<OppositionReport, OppositionReportResponse>(report => report.Adapt<OppositionReportResponse>());
    }
}
