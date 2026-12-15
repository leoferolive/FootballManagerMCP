using System.Globalization;
using FootballManager.Api.Responses.Writes;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Domain.Scouting;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;

namespace FootballManager.Api.PlanTokens;

/// <summary>The write tools, as the token names them: a token only applies to its own tool's request.</summary>
public static class PlanTools
{
    public const string SetTactic = "set_tactic";
    public const string SetSetPieces = "set_set_pieces";
    public const string SetTraining = "set_training";
    public const string ScoutPlayer = "scout_player";
    public const string ScoutTeam = "scout_team";
    public const string ShortlistPlayer = "shortlist_player";
    public const string ShortlistPlayers = "shortlist_players";
    public const string UnshortlistPlayer = "shortlist_player.remove";
    public const string CreateShortlist = "create_shortlist";
    public const string CreateFocus = "create_recruitment_focus";
    public const string RemoveFocus = "remove_recruitment_focus";
    public const string RunPlayerSearch = "run_player_search";
    public const string OfferTrials = "offer_trials";
    public const string EndTrials = "end_trials";
    public const string SetTransferStatus = "set_transfer_status";
    public const string ReplyToMessage = "reply_to_message";
    public const string ContinueGame = "continue_game";
}

/// <summary>A request that may state the dry run's count of players (expectedPlayers); with a token it must agree with it.</summary>
public interface IPlanCount
{
    int? ExpectedPlayers { get; }
}

/// <summary>What else, besides the date, a tool's plan depends on and so its token fingerprints.</summary>
public enum PlanScope
{
    /// <summary>The game's date only.</summary>
    Date,

    /// <summary>The date and the tactic being edited (the active slot, its settings, lineup and bench, the squad).</summary>
    Tactic,

    /// <summary>The date and the training schedule and each player's own training.</summary>
    Training,

    /// <summary>The date and the set pieces' takers and penalty order.</summary>
    SetPieces
}

/// <summary>
/// Opens a write: a dry run takes a fingerprint of the game to bind its token to; an apply redeems the dry run's token
/// against the game as it is now, and is refused (409, or 400 when there is no token) when what was shown is no longer
/// what would be written. Used by the controllers of the write tools.
/// </summary>
public sealed class PlanGuard(
    PlanTokenService tokens,
    IOptions<PlanTokenOptions> options,
    IStatusGameClient status,
    ITacticEditorGameClient tactics,
    ITacticsGameClient setPieces,
    ITrainingGameClient training,
    ILogger<PlanGuard> logger)
{
    /// <param name="tool">One of <see cref="PlanTools"/>.</param>
    /// <param name="scope">What the plan depends on besides the date.</param>
    /// <param name="body">The request body, if any.</param>
    /// <param name="route">The route values, e.g. the player's id.</param>
    public async Task<PlanOpening> OpenAsync(
        string tool, PlanScope scope, bool apply, string? planToken, object? body, CancellationToken cancellationToken,
        params (string Name, object? Value)[] route)
    {
        var request = PlanRequest.Hash(body, route);
        var hasToken = !string.IsNullOrWhiteSpace(planToken);

        // Without a token, an apply is the old way (the tools' own checks) when the fork allows it. continue_game is never
        // allowed: advancing the game can't be undone, so it is always applied from a dry run's plan.
        if (apply && !hasToken && !options.Value.Required && tool != PlanTools.ContinueGame)
        {
            return new PlanOpening(tokens, tool, request, null, null);
        }

        if (apply && !hasToken)
        {
            return PlanOpening.Refused(Problem.NeedsToken(tool));
        }

        PlanState? state;

        try
        {
            state = await ReadStateAsync(scope, body, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Whatever went wrong reading (the game gone, an answer that isn't what it should be): a dry run goes without
            // a token, and an apply is refused below, so nothing is written on a state that wasn't checked.
            state = null;
            logger.LogWarning(exception, "The game state for a {Tool} plan token couldn't be read", tool);
        }

        if (!apply)
        {
            // No state, no token: the dry run itself can't have read the game either.
            return new PlanOpening(tokens, tool, request, state, null);
        }

        if (state is null)
        {
            return PlanOpening.Refused(Problem.Unreadable());
        }

        var verdict = tokens.Redeem(planToken!, tool, request, state, (body as IPlanCount)?.ExpectedPlayers);

        if (!verdict.Accepted)
        {
            logger.LogWarning("{Tool} apply refused: {Status}", tool, verdict.Status);
            return PlanOpening.Refused(Problem.FromVerdict(verdict));
        }

        return new PlanOpening(tokens, tool, request, state, verdict.Count, verdict.Plan);
    }

    private async Task<PlanState?> ReadStateAsync(PlanScope scope, object? body, CancellationToken cancellationToken)
    {
        var readings = await status.ReadAsync(cancellationToken);

        if (readings.Date is not { } date)
        {
            return null;
        }

        var day = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        // The career: two saves can be on the same date (a copy, or the investigation save beside the user's own).
        var career = PlanRequest.HashOf(new { readings.Save?.Name, readings.Save?.IsInvestigationSave, readings.Team });

        return scope switch
        {
            PlanScope.Tactic => new PlanState(day, PlanRequest.HashOf(await tactics.GetTacticAsync(cancellationToken)), "the tactic being edited (its slot, settings, lineup, bench or squad)", career),
            PlanScope.SetPieces => new PlanState(day, PlanRequest.HashOf(await SetPieceFingerprintAsync(body as FootballManager.Api.Requests.Tactics.Editing.SetSetPiecesRequest, cancellationToken)), "the set pieces' takers, penalty order or routines", career),
            PlanScope.Training => new PlanState(day, PlanRequest.HashOf(await TrainingFingerprintAsync(cancellationToken)), "the training schedule or a player's own training", career),
            _ => new PlanState(day, Career: career)
        };
    }

    // What a set-piece plan reads: who takes what, in order (the person by the game's index), and who is responsible.
    private async Task<object> SetPieceFingerprintAsync(
        FootballManager.Api.Requests.Tactics.Editing.SetSetPiecesRequest? request, CancellationToken cancellationToken)
    {
        var read = await setPieces.GetSetPiecesAsync(cancellationToken);

        // A plan that touches routines also depends on them: the active tactic slot and, for each kind named, every routine's
        // categories, spots, instructions (by id) and what each spot offers.
        object? routines = null;
        var kinds = (request?.Instructions?.Select(change => change.Kind) ?? []).Concat(request?.Moves?.Select(move => move.Kind) ?? []).Distinct().Order().ToList();

        if (kinds.Count > 0)
        {
            routines = new
            {
                ActiveSlot = (await tactics.GetTacticAsync(cancellationToken)).ActiveSlot,
                Kinds = (await setPieces.GetSetPieceRoutinesAsync(kinds, cancellationToken)).OrderBy(kind => kind.Kind, StringComparer.Ordinal).Select(kind => new
                {
                    kind.Kind,
                    Routines = kind.Routines.Select(routine => new
                    {
                        routine.Index,
                        Categories = routine.Categories.Select(category => new
                        {
                            category.Type,
                            category.Zone,
                            Spots = category.Spots.Select(spot => new
                            {
                                spot.Slot,
                                spot.Name,
                                spot.InstructionId,
                                spot.Instruction,
                                Options = spot.Options.Select(option => $"{option.Label}:{option.Enabled}")
                            })
                        })
                    })
                })
            };
        }

        static IEnumerable<int>? Indexes(IEnumerable<FootballManager.Domain.Tactics.SetPiecePerson>? list) => list?.Select(person => person.GameIndex);

        static object? Sides(FootballManager.Domain.Tactics.SetPieceTakerSides? sides) =>
            sides is null ? null : new { Left = Indexes(sides.LeftFoot), Right = Indexes(sides.RightFoot) };

        return new
        {
            Penalties = Indexes(read.PenaltyTakers),
            Corners = Sides(read.Takers?.Corners),
            FreeKickDirect = Sides(read.Takers?.FreeKickDirect),
            FreeKickWide = Sides(read.Takers?.FreeKickWide),
            FreeKickLong = Sides(read.Takers?.FreeKickLong),
            ThrowIns = Sides(read.Takers?.ThrowIns),
            Takers = read.Responsibility?.Takers?.ManagerControls,
            Tactic = read.Responsibility?.Tactic?.ManagerControls,
            Personnel = read.Responsibility?.Personnel?.ManagerControls,
            Routines = routines
        };
    }

    // What a training plan reads: the sessions as scheduled and each player's own set-up, not ratings or workloads.
    private async Task<object> TrainingFingerprintAsync(CancellationToken cancellationToken)
    {
        var overview = await training.GetTrainingAsync(cancellationToken);

        return new
        {
            overview.Schedule,
            Sessions = overview.Weeks.SelectMany(week => week.Days.SelectMany(day =>
                day.Sessions.Select(session => new { day.Date, session.Slot, session.Type, session.CanEdit }))),
            Players = overview.Players.Select(player => new
            {
                player.PlayerId,
                player.Position,
                player.RoleKey,
                player.OutOfPossessionRole,
                player.OutOfPossessionRoleId,
                player.FollowsMatchRole,
                Focus = player.Focus?.Id,
                // The game picks an automatic intensity itself and may recompute it: it isn't the user's set-up.
                Intensity = player.IntensityIsAutomatic ? null : player.Intensity?.Id,
                player.IntensityIsAutomatic,
                player.RestDays
            })
        };
    }
}

/// <summary>The outcome of opening a write: refused with a problem to answer, or open for the controller to run.</summary>
public sealed class PlanOpening
{
    private readonly PlanTokenService? _tokens;
    private readonly string _tool = string.Empty;
    private readonly string _request = string.Empty;
    private readonly PlanState? _state;

    private readonly string? _plan;

    internal PlanOpening(PlanTokenService tokens, string tool, string request, PlanState? state, int? count, string? plan = null)
    {
        _plan = plan;
        _tokens = tokens;
        _tool = tool;
        _request = request;
        _state = state;
        Count = count;
    }

    private PlanOpening(ProblemHttpResult problem)
    {
        Problem = problem;
    }

    internal static PlanOpening Refused(ProblemHttpResult problem) => new(problem);

    /// <summary>Set when the write is refused: answer with it, run nothing.</summary>
    public ProblemHttpResult? Problem { get; }

    /// <summary>For tools that count players: the count the dry run's plan had, which the apply agrees to.</summary>
    public int? Count { get; }

    /// <summary>
    /// A key for the steps a plan covers (each player's id and what would be done to him, in any order), kept in the
    /// token: the same player planned for another action (his trial offer withdrawn, then his trial ended) is another plan.
    /// </summary>
    public static string KeyOf(IEnumerable<PlannedPlayer> steps) =>
        PlanRequest.HashOf(steps.Select(step => $"{step.PlayerId}:{step.Action}").Order(StringComparer.Ordinal).ToList());

    /// <summary>
    /// For the apply of a plan that covers players: whether the steps planned now are the ones the dry run showed. True
    /// when the token carries no such key (a token-less apply, or a tool that doesn't cover a list of players).
    /// </summary>
    public bool PlayersMatch(IReadOnlyList<PlannedPlayer> steps) => _plan is null || _plan == KeyOf(steps);

    /// <summary>
    /// Adds the token to a dry run's answer, when there's something to apply: nothing is added to an apply, a plan that
    /// can't be applied (<paramref name="applicable"/> false) or a game that couldn't be fingerprinted.
    /// </summary>
    public T Stamp<T>(T response, bool apply, bool applicable = true, int? count = null, IEnumerable<PlannedPlayer>? steps = null)
        where T : PlannedWriteResponse
    {
        if (apply || !applicable || _tokens is null || _state is null)
        {
            return response;
        }

        var issued = _tokens.Issue(_tool, _request, _state, count, steps is null ? null : KeyOf(steps));
        response.PlanToken = issued.Token;
        response.PlanTokenExpiresAt = issued.ExpiresAt;
        return response;
    }

    /// <summary>
    /// Adds the token to a dry run's answer for a write of one step known by a key (the answer to a message: which
    /// message, which answer with what numbers, on which card), kept in the token like the players' steps are.
    /// </summary>
    public T StampStep<T>(T response, bool apply, bool applicable, string stepKey)
        where T : PlannedWriteResponse
    {
        if (apply || !applicable || _tokens is null || _state is null)
        {
            return response;
        }

        var issued = _tokens.Issue(_tool, _request, _state, null, PlanRequest.HashOf(stepKey));
        response.PlanToken = issued.Token;
        response.PlanTokenExpiresAt = issued.ExpiresAt;
        return response;
    }

    /// <summary>For the apply of a one-step plan: whether the step planned now is the one the dry run showed (true without a token).</summary>
    public bool StepMatches(string stepKey) => _plan is null || _plan == PlanRequest.HashOf(stepKey);

    /// <summary>For answers that count their steps: a token only when something is planned and nothing can't be done.</summary>
    public T Stamp<T>(T response, bool apply, StepCountsResponse counts, IEnumerable<PlannedPlayer>? steps = null)
        where T : PlannedWriteResponse
    {
        return Stamp(response, apply, counts is { Planned: > 0, Failed: 0 }, counts.Planned, steps);
    }
}

internal static class Problem
{
    public static ProblemHttpResult NeedsToken(string tool) => TypedResults.Problem(
        statusCode: StatusCodes.Status400BadRequest,
        title: "One or more validation errors occurred.",
        extensions: new Dictionary<string, object?>
        {
            ["errors"] = new Dictionary<string, string[]>
            {
                ["planToken"] =
                [
                    $"Applying needs the planToken from this tool's dry run. Nothing was changed: call {tool} without apply " +
                    "(a dry run), show the user the plan, and once they agree call again with apply=true and the planToken it returned."
                ]
            }
        });

    public static ProblemHttpResult Unreadable() => TypedResults.Problem(
        statusCode: StatusCodes.Status503ServiceUnavailable,
        title: "Football Manager isn't available.",
        detail: "The game's state couldn't be read to check the planToken, so nothing was written. Check get_game_status and try again.");

    public static ProblemHttpResult FromVerdict(PlanTokenVerdict verdict) => verdict.Status == PlanTokenStatus.Malformed
        ? TypedResults.Problem(
            statusCode: StatusCodes.Status400BadRequest,
            title: "One or more validation errors occurred.",
            extensions: new Dictionary<string, object?>
            {
                ["errors"] = new Dictionary<string, string[]> { ["planToken"] = [verdict.Message!] }
            })
        : TypedResults.Problem(
            statusCode: StatusCodes.Status409Conflict,
            title: "The plan no longer matches what was shown.",
            detail: verdict.Message);
}
