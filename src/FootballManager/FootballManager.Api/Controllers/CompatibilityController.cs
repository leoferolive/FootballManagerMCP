using Asp.Versioning;
using FootballManager.Api.Responses.Status;
using FootballManager.Application.Services;
using Mapster;
using Microsoft.AspNetCore.Mvc;

namespace FootballManager.Api.Controllers;

[ApiController]
[ApiVersion(Versions.V1)]
[Route("api/v{version:apiVersion}/[controller]")]
public class CompatibilityController(IStatusService statusService) : ControllerBase
{
    /// <summary>
    /// Whether the game still speaks the numbers MCPFM was written for, changing nothing: the game's version against the
    /// tested ones, and each action id, event id and field id MCPFM sends, looked up by its name in the game and compared
    /// with the number held in the code (Ok, Different, NotFound, NotChecked), with the ones that have no name to look up
    /// marked Unverifiable. Asks the game again every time: run it after each game update, before any change. Always
    /// answers 200: with the game closed the ids are left out.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<CompatibilityReportResponse>> GetAsync(CancellationToken cancellationToken = default)
    {
        var report = await statusService.GetCompatibilityAsync(cancellationToken);

        return Ok(report.Adapt<CompatibilityReportResponse>());
    }
}
