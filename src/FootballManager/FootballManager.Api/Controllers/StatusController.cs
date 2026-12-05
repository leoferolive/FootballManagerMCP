using Asp.Versioning;
using FootballManager.Api.Responses.Status;
using FootballManager.Application.Services;
using Mapster;
using Microsoft.AspNetCore.Mvc;

namespace FootballManager.Api.Controllers;

[ApiController]
[ApiVersion(Versions.V1)]
[Route("api/v{version:apiVersion}/[controller]")]
public class StatusController(IStatusService statusService) : ControllerBase
{
    /// <summary>
    /// Where the game and the bridge stand, without changing anything: the plugin, the game's version, the open save,
    /// the in-game date, whether Continue is pressable, whether a match is live, whether changes would be accepted and
    /// whether this game version has been tested. Always answers 200: with the game closed the plugin is just not
    /// reachable.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<GameStatusResponse>> GetAsync(CancellationToken cancellationToken = default)
    {
        var status = await statusService.GetStatusAsync(cancellationToken);
        return Ok(status.Adapt<GameStatusResponse>());
    }
}
