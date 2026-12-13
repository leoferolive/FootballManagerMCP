using FluentResults;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Domain.Tactics;
using FootballManager.Domain.Tactics.Editing;

namespace FootballManager.Application.Services;

public interface ITacticsService
{
    Task<Result<TeamTactics>> GetTacticsAsync(
        int? slot = null, bool includeRoleOptions = true, bool includeSetPieces = false, bool includeSetPieceRoutines = false, bool includePlayerInstructions = true, CancellationToken cancellationToken = default);

    Task<Result<RoleFit>> GetRoleFitAsync(
        string position, bool inPossession, int top = TacticsService.DefaultPlayersPerRole, CancellationToken cancellationToken = default);
}

public class TacticsService(ITacticsGameClient gameClient, ITacticEditorGameClient editorClient) : ITacticsService
{
    public const int DefaultPlayersPerRole = 5;
    public const int MaxPlayersPerRole = 40;
    public const int SlotCount = 3;

    // Each slot and phase is one request to the game; a few at a time keeps the game's UI thread unhurried.
    private const int InstructionReadParallelism = 4;

    public async Task<Result<TeamTactics>> GetTacticsAsync(
        int? slot = null, bool includeRoleOptions = true, bool includeSetPieces = false, bool includeSetPieceRoutines = false, bool includePlayerInstructions = true, CancellationToken cancellationToken = default)
    {
        if (slot is < 1 or > SlotCount)
        {
            return Result.Fail<TeamTactics>(new ValidationError(nameof(slot), [$"Must be a tactic slot, 1 to {SlotCount}."]));
        }

        TeamTactics tactics;

        try
        {
            tactics = await gameClient.GetTacticsAsync(slot, cancellationToken);
        }
        catch (GameUnavailableException exception)
        {
            return Result.Fail<TeamTactics>(new GameUnavailableError(exception.Message));
        }

        if (slot is not null && tactics.Slots.Count == 0)
        {
            return Result.Fail<TeamTactics>(new ValidationError(nameof(slot), [$"Tactic slot {slot} isn't set up in the game."]));
        }

        // The role tables are read for the roles' names either way; what's dropped is each position's rating in every other role.
        foreach (var assignment in (tactics.Active?.Lineup ?? []).SelectMany(p => new[] { p.InPossession, p.OutOfPossession }))
        {
            assignment.RoleOptions = includeRoleOptions ? BestFirst(assignment.RoleOptions, r => r.Rating).ToList() : [];
        }

        if (includePlayerInstructions && tactics.Active is { Lineup.Count: > 0 } active)
        {
            await ReadInstructionsAsync(tactics, active, cancellationToken);
        }

        if (includeSetPieces)
        {
            try
            {
                tactics.SetPieces = await gameClient.GetSetPiecesAsync(cancellationToken);

                if (includeSetPieceRoutines)
                {
                    try
                    {
                        tactics.SetPieces.Routines = await gameClient.GetSetPieceRoutinesAsync(SetPieceKinds.WithRoutines, cancellationToken);
                    }
                    catch (GameUnavailableException exception) when (!cancellationToken.IsCancellationRequested)
                    {
                        tactics.SetPieces.Warnings.Add($"routines unavailable: {exception.Message}");
                    }
                }
            }
            catch (GameUnavailableException exception) when (!cancellationToken.IsCancellationRequested)
            {
                tactics.Warnings.Add($"set pieces unavailable: {exception.Message}");
            }
        }

        return Result.Ok(tactics);
    }

    // A failed read leaves that slot's phase without instructions and adds a warning: the rest of the answer stands. When
    // the game stops answering at all (a timeout, no connection), the reads not yet started are skipped: each would wait
    // out the same timeout, a minute apiece.
    private async Task ReadInstructionsAsync(TeamTactics tactics, ActiveTactic active, CancellationToken cancellationToken)
    {
        List<PlayerInstructionGroup> catalog;

        try
        {
            catalog = await editorClient.GetPlayerInstructionGroupsAsync(cancellationToken);
        }
        catch (GameUnavailableException exception) when (!cancellationToken.IsCancellationRequested)
        {
            tactics.Warnings.Add($"player instructions unavailable: {exception.Message}");
            return;
        }

        var reads = active.Lineup.SelectMany(position => new[] { (position, inPossession: true), (position, inPossession: false) }).ToList();
        var warnings = new System.Collections.Concurrent.ConcurrentBag<string>();
        var skipped = 0;
        var gameSilent = false;

        await Parallel.ForEachAsync(
            reads,
            new ParallelOptions { MaxDegreeOfParallelism = InstructionReadParallelism, CancellationToken = cancellationToken },
            async (read, token) =>
            {
                var (position, inPossession) = read;

                if (Volatile.Read(ref gameSilent))
                {
                    Interlocked.Increment(ref skipped);
                    return;
                }

                try
                {
                    var held = await editorClient.GetPlayerInstructionsAsync(position.Index, inPossession, token);
                    var assignment = inPossession ? position.InPossession : position.OutOfPossession;
                    assignment.Instructions = InstructionStates(catalog, held, inPossession);
                }
                catch (GameUnavailableException exception) when (!cancellationToken.IsCancellationRequested)
                {
                    if (exception.InnerException is OperationCanceledException or HttpRequestException)
                    {
                        Volatile.Write(ref gameSilent, true);
                    }

                    warnings.Add($"player instructions of slot {position.Index} ({(inPossession ? "in" : "out of")} possession) unavailable: {exception.Message}");
                }
            });

        tactics.Warnings.AddRange(warnings.Order());

        if (skipped > 0)
        {
            tactics.Warnings.Add($"player instructions of {skipped} more slot phases not read: the game stopped answering.");
        }
    }

    // Only the groups that say something: an option set (by the user or the role) or a lock. A group left out is not set
    // and free to set; get_tactic_options lists every group.
    private static List<PlayerInstructionState> InstructionStates(
        List<PlayerInstructionGroup> catalog, Dictionary<string, PlayerInstructionSetting> held, bool inPossession)
    {
        return catalog
            .Where(group => group.InPossession == inPossession && held.ContainsKey(group.Key))
            .Select(group =>
            {
                var setting = held[group.Key];
                var optionKey = setting.Option == TacticEditingService.NoInstruction ? null : setting.Option;

                return new PlayerInstructionState
                {
                    GroupKey = group.Key,
                    GroupLabel = group.Label,
                    OptionKey = optionKey,
                    OptionLabel = optionKey is null ? null : group.Options.FirstOrDefault(o => o.Key == optionKey)?.Label,
                    Locked = setting.Locked
                };
            })
            .Where(state => state.OptionKey is not null || state.Locked)
            .ToList();
    }

    public async Task<Result<RoleFit>> GetRoleFitAsync(
        string position, bool inPossession, int top = DefaultPlayersPerRole, CancellationToken cancellationToken = default)
    {
        // Enum.TryParse also takes numbers, which aren't positions.
        if (!Enum.TryParse<PitchPosition>(position, ignoreCase: true, out var pitchPosition) || int.TryParse(position, out _))
        {
            return Result.Fail<RoleFit>(new ValidationError(
                nameof(position), [$"Unknown position '{position}'. Use one of {string.Join(", ", Enum.GetNames<PitchPosition>())}."]));
        }

        if (top is < 1 or > MaxPlayersPerRole)
        {
            return Result.Fail<RoleFit>(new ValidationError(nameof(top), [$"Must be between 1 and {MaxPlayersPerRole}."]));
        }

        RoleFit fit;

        try
        {
            fit = await gameClient.GetRoleFitAsync(pitchPosition, inPossession, cancellationToken);
        }
        catch (GameUnavailableException exception)
        {
            return Result.Fail<RoleFit>(new GameUnavailableError(exception.Message));
        }

        foreach (var role in fit.Roles)
        {
            role.Players = BestFirst(role.Players, p => p.Rating).Take(top).ToList();
        }

        return Result.Ok(fit);
    }

    private static IEnumerable<T> BestFirst<T>(IEnumerable<T> items, Func<T, Rating?> rating)
    {
        return items.OrderByDescending(i => rating(i)?.Max ?? -1).ThenByDescending(i => rating(i)?.Min ?? -1);
    }
}
