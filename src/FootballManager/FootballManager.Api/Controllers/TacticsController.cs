using Asp.Versioning;
using FootballManager.Api.Extensions;
using FootballManager.Api.PlanTokens;
using FootballManager.Api.Requests.Tactics.Editing;
using FootballManager.Api.Responses.Tactics;
using FootballManager.Api.Responses.Tactics.Editing;
using FootballManager.Application.Services;
using FootballManager.Domain.Tactics;
using FootballManager.Domain.Tactics.Editing;
using Mapster;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace FootballManager.Api.Controllers;

[ApiController]
[ApiVersion(Versions.V1)]
[Route("api/v{version:apiVersion}/[controller]")]
public class TacticsController(ITacticsService tacticsService, ITacticEditingService tacticEditingService, ISetPieceEditingService setPieceEditing, PlanGuard plans) : ControllerBase
{
    /// <summary>
    /// The user's three tactic slots with the game's tactical effectiveness ratings, and the active tactic in full,
    /// read live from the running game.
    /// </summary>
    /// <param name="slot">Only this slot (1-3) is evaluated and listed; the active tactic comes only when it is this slot.</param>
    /// <param name="includeRoleOptions">False leaves out each lineup position's rating in every other role (about 14 KB for a full squad).</param>
    /// <param name="includeSetPieces">True adds the captain and vice-captain (one more read).</param>
    /// <param name="includeSetPieceRoutines">With includeSetPieces: also the attacking routines of each kind, spot by spot (about twenty reads).</param>
    /// <param name="includePlayerInstructions">False leaves out each lineup slot's player instructions in both phases (22 more reads of the game, a few at a time).</param>
    [HttpGet]
    public async Task<Results<Ok<TeamTacticsResponse>, ProblemHttpResult>> GetAsync(
        [FromQuery] int? slot = null,
        [FromQuery] bool includeRoleOptions = true,
        [FromQuery] bool includeSetPieces = false,
        [FromQuery] bool includeSetPieceRoutines = false,
        [FromQuery] bool includePlayerInstructions = true,
        CancellationToken cancellationToken = default)
    {
        var result = await tacticsService.GetTacticsAsync(slot, includeRoleOptions, includeSetPieces, includeSetPieceRoutines, includePlayerInstructions, cancellationToken);
        return result.ToGetResult<TeamTactics, TeamTacticsResponse>(t => t.Adapt<TeamTacticsResponse>());
    }

    /// <summary>Every role available at a position, with the squad players best rated in each.</summary>
    /// <param name="position">FM's abbreviation: GK, SW, DR, DL, DC, WBR, WBL, DM, MR, ML, MC, AMR, AML, AMC or ST.</param>
    /// <param name="inPossession">The in-possession roles, or the out-of-possession ones.</param>
    /// <param name="top">How many players to list per role, best first.</param>
    [HttpGet("role-fit")]
    public async Task<Results<Ok<RoleFitResponse>, ProblemHttpResult>> GetRoleFitAsync(
        [FromQuery] string position,
        [FromQuery] bool inPossession = true,
        [FromQuery] int top = TacticsService.DefaultPlayersPerRole,
        CancellationToken cancellationToken = default)
    {
        var result = await tacticsService.GetRoleFitAsync(position, inPossession, top, cancellationToken);
        return result.ToGetResult<RoleFit, RoleFitResponse>(f => f.Adapt<RoleFitResponse>());
    }

    /// <summary>
    /// Everything a tactic can be set to, by key (the game's English identifiers) with the game's labels: styles,
    /// mentalities, each phase's formations, team instructions with the active tactic's options, player instruction
    /// groups and role keys.
    /// </summary>
    [HttpGet("options")]
    public async Task<Results<Ok<TacticOptionsResponse>, ProblemHttpResult>> GetOptionsAsync(
        CancellationToken cancellationToken = default)
    {
        var result = await tacticEditingService.GetOptionsAsync(cancellationToken);
        return result.ToGetResult<TacticOptions, TacticOptionsResponse>(o => o.Adapt<TacticOptionsResponse>());
    }

    /// <summary>
    /// Changes a tactic slot: checks the changes and plans the game's steps, and with <paramref name="apply"/> writes
    /// them, the slot becoming the one the team plays.
    /// </summary>
    /// <param name="request">What to change, by key; anything left out stays as it is.</param>
    /// <param name="apply">False (the default) changes nothing in the game; true writes, once the user has agreed.</param>
    /// <param name="planToken">With apply: the token of the dry run that showed this plan (409 when the request or the tactic changed since).</param>
    [HttpPost]
    public async Task<Results<Ok<TacticEditResponse>, ProblemHttpResult>> SetAsync(
        [FromBody] SetTacticRequest request,
        [FromQuery] bool apply = false,
        [FromQuery] string? planToken = null,
        CancellationToken cancellationToken = default)
    {
        var plan = await plans.OpenAsync(PlanTools.SetTactic, PlanScope.Tactic, apply, planToken, request, cancellationToken);

        if (plan.Problem is { } problem)
        {
            return problem;
        }

        var result = await tacticEditingService.SetTacticAsync(request.Adapt<TacticChanges>(), apply, cancellationToken);
        return result.ToGetResult<TacticEdit, TacticEditResponse>(e =>
        {
            var response = e.Adapt<TacticEditResponse>();
            return plan.Stamp(response, apply, response.Counts);
        });
    }

    /// <summary>
    /// Changes the set pieces the way the Set Pieces screen does (taker lists, the assistant's fill, penalty order and
    /// routine spots); refused when the matching work is delegated. A dry run plans; apply writes and reads each step back.
    /// </summary>
    [HttpPost("set-pieces")]
    public async Task<Results<Ok<SetPieceEditResponse>, ProblemHttpResult>> SetSetPiecesAsync(
        [FromBody] SetSetPiecesRequest request,
        [FromQuery] bool apply = false,
        [FromQuery] string? planToken = null,
        CancellationToken cancellationToken = default)
    {
        var plan = await plans.OpenAsync(PlanTools.SetSetPieces, PlanScope.SetPieces, apply, planToken, request, cancellationToken);

        if (plan.Problem is { } problem)
        {
            return problem;
        }

        var result = await setPieceEditing.SetAsync(request.Adapt<SetPieceChanges>(), apply, cancellationToken);
        return result.ToGetResult<SetPieceEdit, SetPieceEditResponse>(e =>
        {
            var response = e.Adapt<SetPieceEditResponse>();
            return plan.Stamp(response, apply, response.Counts);
        });
    }
}
