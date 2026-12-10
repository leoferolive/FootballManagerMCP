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
    /// game shows. Who handles which responsibility is not read yet. Reads only.
    /// </summary>
    [HttpGet]
    public async Task<Results<Ok<ClubStaffResponse>, ProblemHttpResult>> GetAsync(CancellationToken cancellationToken = default)
    {
        var result = await staffService.GetStaffAsync(cancellationToken);
        return result.ToGetResult<ClubStaff, ClubStaffResponse>(staff => staff.Adapt<ClubStaffResponse>());
    }
}
