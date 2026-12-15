using Asp.Versioning;
using FootballManager.Api.Extensions;
using FootballManager.Api.Requests.Replacements;
using FootballManager.Api.Responses.Replacements;
using FootballManager.Application.Services;
using FootballManager.Domain.Replacements;
using Mapster;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace FootballManager.Api.Controllers;

[ApiController]
[ApiVersion(Versions.V1)]
[Route("api/v{version:apiVersion}/squad/replacements")]
public class ReplacementsController(IReplacementsService replacementsService) : ControllerBase
{
    /// <summary>
    /// Replacement audit: players of a league or of the user's scouting lists who produce at least minProduction percent of one
    /// of the user's players on his position group's stats and cost less. Ratios only: the raw money is pounds sterling.
    /// </summary>
    [HttpGet]
    public async Task<Results<Ok<ReplacementAuditResponse>, ProblemHttpResult>> GetAsync(
        [FromQuery] ReplacementsRequest request,
        CancellationToken cancellationToken = default)
    {
        var query = new ReplacementsQuery(
            request.PlayerId, request.Source, request.Competition, request.PositionGroup, request.MinMinutes, request.Metrics,
            request.MinProduction, request.MaxWageRatio, request.MaxAge, request.Limit, request.IncludeUnknownCost, request.RankBy,
            request.CandidatesRead, request.Squad);
        var result = await replacementsService.FindReplacementsAsync(query, cancellationToken);
        return result.ToGetResult<ReplacementAudit, ReplacementAuditResponse>(audit => audit.Adapt<ReplacementAuditResponse>());
    }
}
