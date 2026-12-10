using FluentResults;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Domain.Tactics;

namespace FootballManager.Application.Services;

public interface ITacticsService
{
    Task<Result<TeamTactics>> GetTacticsAsync(
        int? slot = null, bool includeRoleOptions = true, bool includeSetPieces = false, bool includeSetPieceRoutines = false, CancellationToken cancellationToken = default);

    Task<Result<RoleFit>> GetRoleFitAsync(
        string position, bool inPossession, int top = TacticsService.DefaultPlayersPerRole, CancellationToken cancellationToken = default);
}

public class TacticsService(ITacticsGameClient gameClient) : ITacticsService
{
    public const int DefaultPlayersPerRole = 5;
    public const int MaxPlayersPerRole = 40;
    public const int SlotCount = 3;

    public async Task<Result<TeamTactics>> GetTacticsAsync(
        int? slot = null, bool includeRoleOptions = true, bool includeSetPieces = false, bool includeSetPieceRoutines = false, CancellationToken cancellationToken = default)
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
