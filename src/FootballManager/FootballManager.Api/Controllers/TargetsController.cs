using Asp.Versioning;
using FootballManager.Api.Responses.Targets;
using FootballManager.Application.Targets;
using Microsoft.AspNetCore.Mvc;

namespace FootballManager.Api.Controllers;

[ApiController]
[ApiVersion(Versions.V1)]
[Route("api/v{version:apiVersion}/[controller]")]
public class TargetsController(IGameTargets targets) : ControllerBase
{
    /// <summary>
    /// The games the API can reach (the PC's, the Steam Deck's) and which one is active: each with whether its plugin answers, the
    /// save loaded, the game's version, whether it is the active one and whether it conflicts with another. Only one game may be
    /// connected at a time; with two, changes are refused and reads need a target (header X-MCPFM-Target or ?target=). Tokens
    /// are never shown. Always answers 200.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<TargetsResponse>> GetAsync(CancellationToken cancellationToken = default)
    {
        var overview = await targets.GetAsync(cancellationToken);

        return Ok(new TargetsResponse
        {
            Active = overview.Active,
            Conflict = overview.Conflict,
            SameSave = overview.SameSave,
            Warning = overview.Warning,
            Targets = overview.Targets.Select(target => new TargetResponse
            {
                Name = target.Name,
                Reachable = target.Reachable,
                Busy = target.Busy,
                SaveLoaded = target.SaveLoaded,
                SaveName = target.SaveName,
                GameVersion = target.GameVersion,
                Active = target.Active,
                Conflict = target.Conflict
            }).ToList()
        });
    }
}
