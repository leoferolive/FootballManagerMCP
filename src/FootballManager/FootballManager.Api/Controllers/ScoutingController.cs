using Asp.Versioning;
using FootballManager.Api.Extensions;
using FootballManager.Api.PlanTokens;
using FootballManager.Api.Requests.Scouting;
using FootballManager.Api.Responses.FunctionScores;
using FootballManager.Api.Responses.Scouting;
using FootballManager.Application.Services;
using FootballManager.Domain.FunctionScores;
using FootballManager.Domain.Scouting;
using FluentResults;
using Mapster;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace FootballManager.Api.Controllers;

[ApiController]
[ApiVersion(Versions.V1)]
[Route("api/v{version:apiVersion}/[controller]")]
public class ScoutingController(
    IScoutingService scoutingService, IScoutingEditingService editingService, IPlayerSearchService searchService, PlanGuard plans) : ControllerBase
{
    /// <summary>
    /// The club's scouting, read live from the running game: the scouting centre's counts, the scouts with their
    /// judging ability and potential, and every recruitment focus with its brief and how many players it has found.
    /// </summary>
    [HttpGet]
    public async Task<Results<Ok<ScoutingOverviewResponse>, ProblemHttpResult>> GetAsync(
        CancellationToken cancellationToken = default)
    {
        var result = await scoutingService.GetOverviewAsync(cancellationToken);
        return result.ToGetResult<ScoutingOverview, ScoutingOverviewResponse>(o => o.Adapt<ScoutingOverviewResponse>());
    }

    /// <summary>The players of one of the user's scouting lists, as the club's scouting knows them, best graded first.</summary>
    /// <param name="source">Recommendations (the scouting centre's), Shortlist, Focus, or Search (the game's player search).</param>
    /// <param name="focusId">The recruitment focus, for the Focus source.</param>
    /// <param name="pool">For a focus: Recommended, Current (still being assessed) or NearMiss.</param>
    /// <param name="includeAttributes">Add each player's visible attributes, as ranges while knowledge is partial.</param>
    /// <param name="includeHidden">Add hidden attributes and current/potential ability (masked without the In-Game Editor).</param>
    /// <param name="includeReport">Add each player's latest scout report: pros, cons, fee, wage demands and interest.</param>
    /// <param name="limit">At most this many players (1-200); the search reads 50 by default, in its own order.</param>
    /// <param name="statGroups">
    /// Add each player's season numbers for these groups (repeat the parameter): shooting, creating, passing, defending,
    /// pressing, aerial, physical, goalkeeping, discipline. Per 90 minutes, with "usage" (appearances, minutes, whether the game
    /// tracked him in detail) always added; under 90 minutes there's only "usage". Stats aren't masked by scouting.
    /// </param>
    /// <param name="minMinutes">
    /// Leave out whoever has played fewer season minutes than this (0-10000), and whoever has no minutes data at all (0 keeps
    /// players with 0 minutes). Adds each player's "usage".
    /// </param>
    /// <param name="sortBy">
    /// Order by a stat, highest first, players without it last: "group.stat" such as pressing.pressuresAttemptedPer90,
    /// or the stat alone (progressivePassesPer90), or a usage number (minutes, appearances, distanceKmPer90); a leading "-"
    /// puts the lowest first (-possessionLostPer90). That stat's group is added to the answer. Sorting by a per-90 rate or a percentage (not a total) without
    /// minMinutes holds players to 450 minutes (minMinutes=0 lifts that). For the search this ranks its first scanLimit
    /// results, then reads the best "limit" in full.
    /// </param>
    /// <param name="scanLimit">For a ranked search, how many of its results to rank (1-5000, 2000 by default).</param>
    /// <param name="format">json (default), table (a header and rows of the columns) or csv (the same as text, ';' between fields, '.' as the decimal separator).</param>
    /// <param name="columns">
    /// For table and csv (repeat the parameter): name, age, club, wage, ..., 'attr.&lt;Attribute&gt;' or any stat key or composite; the stat groups and
    /// attributes the columns need are read without asking for them.
    /// </param>
    [HttpGet("players")]
    public async Task<Results<Ok<ScoutedPlayerListResponse>, Ok<PlayerTableResponse>, ProblemHttpResult>> GetPlayersAsync(
        [FromQuery] ScoutingSource source = ScoutingSource.Recommendations,
        [FromQuery] int? focusId = null,
        [FromQuery] FocusPool pool = FocusPool.Recommended,
        [FromQuery] bool includeAttributes = false,
        [FromQuery] bool includeHidden = false,
        [FromQuery] bool includeReport = false,
        [FromQuery] int? limit = null,
        [FromQuery] List<string>? statGroups = null,
        [FromQuery] int? minMinutes = null,
        [FromQuery] string? sortBy = null,
        [FromQuery] int? scanLimit = null,
        [FromQuery] string? format = null,
        [FromQuery] List<string>? columns = null,
        CancellationToken cancellationToken = default)
    {
        var plan = ScoutedPlayerTables.Plan(format, columns);

        if (plan.IsFailed)
        {
            var failed = plan.ToResult<ScoutedPlayerList>().ToGetResult<ScoutedPlayerList, ScoutedPlayerListResponse>(_ => throw new InvalidOperationException());
            return (ProblemHttpResult)failed.Result;
        }

        var table = plan.Value;
        var result = await scoutingService.GetPlayersAsync(
            source, focusId, pool, includeAttributes || table?.IncludeAttributes == true, includeHidden, includeReport, limit,
            table is null ? statGroups : [.. statGroups ?? [], .. table.StatGroups], minMinutes, sortBy, scanLimit, cancellationToken: cancellationToken);

        if (table is not null && result.IsSuccess)
        {
            var built = table.Build(result.Value);
            var csv = table.Format == OutputFormat.Csv;
            var warnings = result.Value.Warnings is { Count: > 0 } found ? found : null;

            return TypedResults.Ok(new PlayerTableResponse
            {
                Format = csv ? "csv" : "table",
                Count = built.Rows.Count,
                Total = result.Value.Total > built.Rows.Count ? result.Value.Total : null,
                Columns = csv ? null : built.Columns,
                Rows = csv ? null : built.Rows,
                Csv = csv ? PlayerTableCsv.Write(built) : null,
                Warnings = warnings
            });
        }

        var mapped = result.ToGetResult<ScoutedPlayerList, ScoutedPlayerListResponse>(l => l.Adapt<ScoutedPlayerListResponse>());
        return mapped.Result is Ok<ScoutedPlayerListResponse> ok ? ok : (ProblemHttpResult)mapped.Result;
    }

    /// <summary>
    /// Runs the game's player search with these filters, replacing the rules and quick filters its search screen held
    /// (the interest only changes when given). Checks everything against the game first and returns what the search
    /// holds now; writes only with apply=true. The results are then read with source=Search.
    /// </summary>
    [HttpPut("search")]
    public async Task<Results<Ok<PlayerSearchChangeResponse>, ProblemHttpResult>> RunSearchAsync(
        [FromBody] RunPlayerSearchRequest request,
        [FromQuery] bool apply = false,
        [FromQuery] string? planToken = null,
        CancellationToken cancellationToken = default)
    {
        var plan = await plans.OpenAsync(PlanTools.RunPlayerSearch, PlanScope.Date, apply, planToken, request, cancellationToken);

        if (plan.Problem is { } problem)
        {
            return problem;
        }

        var result = await searchService.RunAsync(request.Adapt<PlayerSearchCriteria>(), apply, cancellationToken);
        return result.ToGetResult<PlayerSearchChange, PlayerSearchChangeResponse>(c => plan.Stamp(c.Adapt<PlayerSearchChangeResponse>(), apply));
    }

    /// <summary>
    /// Creates a recruitment focus through the game's focus wizard: its name, areas, positions, age range and minimum
    /// ability and potential stars. Checks everything against the game first; writes only with apply=true.
    /// </summary>
    [HttpPost("focuses")]
    public async Task<Results<Ok<FocusCreationResponse>, ProblemHttpResult>> CreateFocusAsync(
        [FromBody] CreateFocusRequest request,
        [FromQuery] bool apply = false,
        [FromQuery] string? planToken = null,
        CancellationToken cancellationToken = default)
    {
        var plan = await plans.OpenAsync(PlanTools.CreateFocus, PlanScope.Date, apply, planToken, request, cancellationToken);

        if (plan.Problem is { } problem)
        {
            return problem;
        }

        var result = await editingService.CreateFocusAsync(request.Adapt<FocusBrief>(), apply, cancellationToken);
        return result.ToGetResult<FocusCreation, FocusCreationResponse>(c => plan.Stamp(c.Adapt<FocusCreationResponse>(), apply));
    }

    /// <summary>Removes a recruitment focus; only with apply=true.</summary>
    [HttpDelete("focuses/{focusId:int}")]
    public async Task<Results<Ok<FocusRemovalResponse>, ProblemHttpResult>> RemoveFocusAsync(
        int focusId,
        [FromQuery] bool apply = false,
        [FromQuery] string? planToken = null,
        CancellationToken cancellationToken = default)
    {
        var plan = await plans.OpenAsync(PlanTools.RemoveFocus, PlanScope.Date, apply, planToken, null, cancellationToken, ("focusId", focusId));

        if (plan.Problem is { } problem)
        {
            return problem;
        }

        var result = await editingService.RemoveFocusAsync(focusId, apply, cancellationToken);
        return result.ToGetResult<FocusRemoval, FocusRemovalResponse>(r => plan.Stamp(r.Adapt<FocusRemovalResponse>(), apply));
    }

    /// <summary>
    /// Sends a scout (named, or any) to watch a player from the user's scouting lists, through the player's menu in the
    /// game; only with apply=true.
    /// </summary>
    [HttpPost("players/{playerId:int}/scout")]
    public async Task<Results<Ok<PlayerScoutingChangeResponse>, ProblemHttpResult>> ScoutPlayerAsync(
        int playerId,
        [FromBody] ScoutPlayerRequest request,
        [FromQuery] bool apply = false,
        [FromQuery] string? planToken = null,
        CancellationToken cancellationToken = default)
    {
        var plan = await plans.OpenAsync(PlanTools.ScoutPlayer, PlanScope.Date, apply, planToken, request, cancellationToken, ("playerId", playerId));

        if (plan.Problem is { } problem)
        {
            return problem;
        }

        var result = await editingService.ScoutPlayerAsync(playerId, request.Scout, request.Duration, apply, cancellationToken);
        return result.ToGetResult<PlayerScoutingChange, PlayerScoutingChangeResponse>(c => plan.Stamp(c.Adapt<PlayerScoutingChangeResponse>(), apply, !c.ConfirmationIsWarning));
    }

    /// <summary>
    /// Sends a scout (named, or any) to watch every player of a team who isn't watched yet, one assignment each, through
    /// each player's menu in the game; only with apply=true and the dry run's count of players (expectedPlayers).
    /// </summary>
    [HttpPost("teams/{teamId:int}/scout")]
    public async Task<Results<Ok<TeamScoutingChangeResponse>, ProblemHttpResult>> ScoutTeamAsync(
        int teamId,
        [FromBody] ScoutTeamRequest request,
        [FromQuery] bool apply = false,
        [FromQuery] string? planToken = null,
        CancellationToken cancellationToken = default)
    {
        var plan = await plans.OpenAsync(PlanTools.ScoutTeam, PlanScope.Date, apply, planToken, request, cancellationToken, ("teamId", teamId));

        if (plan.Problem is { } problem)
        {
            return problem;
        }

        var result = await editingService.ScoutTeamAsync(teamId, request.Scout, request.Duration, plan.Count ?? request.ExpectedPlayers, apply, cancellationToken, plan.PlayersMatch);
        return result.ToGetResult<TeamScoutingChange, TeamScoutingChangeResponse>(c =>
        {
            var response = c.Adapt<TeamScoutingChangeResponse>();
            return plan.Stamp(response, apply, response.Counts, c.Players.Select(player => new PlannedPlayer(player.PlayerId, player.Action)));
        });
    }

    /// <summary>Makes a new shortlist by name; only with apply=true.</summary>
    [HttpPost("shortlists")]
    public async Task<Results<Ok<ShortlistCreationResponse>, ProblemHttpResult>> CreateShortlistAsync(
        [FromBody] CreateShortlistRequest request,
        [FromQuery] bool apply = false,
        [FromQuery] string? planToken = null,
        CancellationToken cancellationToken = default)
    {
        var plan = await plans.OpenAsync(PlanTools.CreateShortlist, PlanScope.Date, apply, planToken, request, cancellationToken);

        if (plan.Problem is { } problem)
        {
            return problem;
        }

        var result = await editingService.CreateShortlistAsync(request.Name, apply, cancellationToken);
        return result.ToGetResult<ShortlistCreation, ShortlistCreationResponse>(c => plan.Stamp(c.Adapt<ShortlistCreationResponse>(), apply));
    }

    /// <summary>
    /// Adds a player from the user's scouting lists, the database search or a competition's stats to one of the
    /// shortlists; only with apply=true.
    /// </summary>
    [HttpPost("players/{playerId:int}/shortlist")]
    public async Task<Results<Ok<PlayerScoutingChangeResponse>, ProblemHttpResult>> ShortlistPlayerAsync(
        int playerId,
        [FromBody] ShortlistPlayerRequest request,
        [FromQuery] bool apply = false,
        [FromQuery] string? planToken = null,
        CancellationToken cancellationToken = default)
    {
        var plan = await plans.OpenAsync(PlanTools.ShortlistPlayer, PlanScope.Date, apply, planToken, request, cancellationToken, ("playerId", playerId));

        if (plan.Problem is { } problem)
        {
            return problem;
        }

        var result = await editingService.ShortlistPlayerAsync(playerId, request.Shortlist, request.Duration, apply, cancellationToken);
        return result.ToGetResult<PlayerScoutingChange, PlayerScoutingChangeResponse>(c => plan.Stamp(c.Adapt<PlayerScoutingChangeResponse>(), apply, !c.ConfirmationIsWarning));
    }

    /// <summary>
    /// Adds several players to one of the shortlists, through each player's menu in the game; only with apply=true and
    /// the planToken of the dry run (its count of players, expectedPlayers, is then optional).
    /// </summary>
    [HttpPost("players/shortlist")]
    public async Task<Results<Ok<ShortlistChangesResponse>, ProblemHttpResult>> ShortlistPlayersAsync(
        [FromBody] ShortlistPlayersRequest request,
        [FromQuery] bool apply = false,
        [FromQuery] string? planToken = null,
        CancellationToken cancellationToken = default)
    {
        var plan = await plans.OpenAsync(PlanTools.ShortlistPlayers, PlanScope.Date, apply, planToken, request, cancellationToken);

        if (plan.Problem is { } problem)
        {
            return problem;
        }

        var result = await editingService.ShortlistPlayersAsync(
            request.PlayerIds, request.Shortlist, request.Duration, plan.Count ?? request.ExpectedPlayers, apply, cancellationToken, plan.PlayersMatch);

        return result.ToGetResult<ShortlistChanges, ShortlistChangesResponse>(c =>
        {
            var response = c.Adapt<ShortlistChangesResponse>();
            return plan.Stamp(response, apply, response.Counts, c.Players.Select(player => new PlannedPlayer(player.PlayerId, player.Action)));
        });
    }

    /// <summary>Takes a player off the shortlist; only with apply=true.</summary>
    [HttpDelete("players/{playerId:int}/shortlist")]
    public async Task<Results<Ok<PlayerScoutingChangeResponse>, ProblemHttpResult>> UnshortlistPlayerAsync(
        int playerId,
        [FromQuery] bool apply = false,
        [FromQuery] string? planToken = null,
        CancellationToken cancellationToken = default)
    {
        var plan = await plans.OpenAsync(PlanTools.UnshortlistPlayer, PlanScope.Date, apply, planToken, null, cancellationToken, ("playerId", playerId));

        if (plan.Problem is { } problem)
        {
            return problem;
        }

        var result = await editingService.UnshortlistPlayerAsync(playerId, apply, cancellationToken);
        return result.ToGetResult<PlayerScoutingChange, PlayerScoutingChangeResponse>(c => plan.Stamp(c.Adapt<PlayerScoutingChangeResponse>(), apply, !c.ConfirmationIsWarning));
    }
}
