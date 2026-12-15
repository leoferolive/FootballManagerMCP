using Asp.Versioning;
using FootballManager.Api.Extensions;
using FootballManager.Api.Responses.Staff;
using FootballManager.Application.Services;
using FootballManager.Domain.Staff;
using Mapster;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace FootballManager.Api.Controllers;

[ApiController]
[ApiVersion(Versions.V1)]
[Route("api/v{version:apiVersion}/club/staff")]
public class StaffController(IStaffService staffService) : ControllerBase
{
    /// <summary>
    /// The user's club's staff, read live from the running game: id, name, job, contract end and the staff attributes the
    /// game shows; with includeResponsibilities, who handles which responsibility (dozens of game reads, a few seconds). Reads only.
    /// </summary>
    /// <param name="includeResponsibilities">Also read the responsibilities matrix (28 game reads for the first team, six at a time).</param>
    /// <param name="allTeams">With includeResponsibilities: also the youth and reserve teams' groups (here under-20 and under-17; 46 reads); ignored, with a warning, without includeResponsibilities.</param>
    /// <param name="department">Only this department's people: Coaching, Recruitment or Medical.</param>
    /// <param name="includeCoaching">
    /// Also the departments' headcounts, board limits and vacancies, the training coaching categories (the main coach's rating, workload
    /// Light to VeryHeavy, the coaches assigned) and each coach's assignments. Two more reads.
    /// </param>
    [HttpGet]
    public async Task<Results<Ok<ClubStaffResponse>, ProblemHttpResult>> GetAsync(
        [FromQuery] bool includeResponsibilities = false,
        [FromQuery] bool allTeams = false,
        [FromQuery] string? department = null,
        [FromQuery] bool includeCoaching = false,
        CancellationToken cancellationToken = default)
    {
        var result = await staffService.GetStaffAsync(includeResponsibilities, allTeams, department, includeCoaching, cancellationToken);
        return result.ToGetResult<ClubStaff, ClubStaffResponse>(staff => staff.Adapt<ClubStaffResponse>());
    }
}
