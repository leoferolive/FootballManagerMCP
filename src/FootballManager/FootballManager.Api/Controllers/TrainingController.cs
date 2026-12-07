using Asp.Versioning;
using FootballManager.Api.Extensions;
using FootballManager.Api.PlanTokens;
using FootballManager.Api.Requests.Training;
using FootballManager.Api.Responses.Training;
using FootballManager.Application.Services;
using FootballManager.Domain.Training;
using Mapster;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace FootballManager.Api.Controllers;

[ApiController]
[ApiVersion(Versions.V1)]
[Route("api/v{version:apiVersion}/[controller]")]
public class TrainingController(ITrainingService trainingService, PlanGuard plans) : ControllerBase
{
    /// <summary>
    /// The team's training, read live from the running game: this week's and next week's sessions, the session types,
    /// and each player's own training (position and role, additional focus, intensity, rating, workload). With
    /// includePositionOptions=true also the positions and in-possession roles players can train (a larger read).
    /// </summary>
    [HttpGet]
    public async Task<Results<Ok<TrainingResponse>, ProblemHttpResult>> GetAsync(
        [FromQuery] bool includePositionOptions = false, CancellationToken cancellationToken = default)
    {
        var result = await trainingService.GetTrainingAsync(includePositionOptions, cancellationToken);
        return result.ToGetResult<TrainingOverview, TrainingResponse>(training => training.Adapt<TrainingResponse>());
    }

    /// <summary>
    /// Changes players' training position and role, additional focus, out-of-possession role and intensity, and sessions of this week's or next week's schedule, as the
    /// game's training screens do; a dry run unless apply=true (then with the planToken the dry run returned), each
    /// change read back once sent.
    /// </summary>
    [HttpPost]
    public async Task<Results<Ok<TrainingChangesResponse>, ProblemHttpResult>> SetAsync(
        [FromBody] SetTrainingRequest request,
        [FromQuery] bool apply = false,
        [FromQuery] string? planToken = null,
        CancellationToken cancellationToken = default)
    {
        var plan = await plans.OpenAsync(PlanTools.SetTraining, PlanScope.Training, apply, planToken, request, cancellationToken);

        if (plan.Problem is { } problem)
        {
            return problem;
        }

        var result = await trainingService.SetTrainingAsync(request.Adapt<TrainingEdits>(), apply, cancellationToken);
        return result.ToGetResult<TrainingChanges, TrainingChangesResponse>(changes =>
        {
            var response = changes.Adapt<TrainingChangesResponse>();
            return plan.Stamp(response, apply, response.Counts);
        });
    }
}
