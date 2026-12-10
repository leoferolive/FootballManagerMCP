using FootballManager.Domain.Tactics;

namespace FootballManager.Application.Interfaces;

/// <summary>Reads tactics from the running game. Throws <see cref="Exceptions.GameUnavailableException"/> when it can't.</summary>
public interface ITacticsGameClient
{
    /// <summary>
    /// Returns the user's three tactic slots with the game's effectiveness ratings, and the active tactic in full. With a
    /// <paramref name="slot"/> (1-3) only that slot is evaluated, and the active tactic is read only when it is that slot.
    /// </summary>
    Task<TeamTactics> GetTacticsAsync(int? slot = null, CancellationToken cancellationToken = default);

    /// <summary>Returns the team's captain and vice-captain.</summary>
    Task<SetPieces> GetSetPiecesAsync(CancellationToken cancellationToken = default);

    /// <summary>Returns the attacking routines of <paramref name="kinds"/> (<see cref="Domain.Tactics.SetPieceKinds.WithRoutines"/>), spot by spot.</summary>
    Task<List<Domain.Tactics.SetPieceRoutines>> GetSetPieceRoutinesAsync(IReadOnlyCollection<string> kinds, CancellationToken cancellationToken = default);

    /// <summary>Returns every role available at <paramref name="position"/> with each squad player's rating in it.</summary>
    Task<RoleFit> GetRoleFitAsync(PitchPosition position, bool inPossession, CancellationToken cancellationToken = default);
}
