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

    /// <summary>Returns the captains and who is responsible for the set pieces (and their takers, as far as the game sends them).</summary>
    Task<SetPieces> GetSetPiecesAsync(CancellationToken cancellationToken = default);

    /// <summary>Returns every role available at <paramref name="position"/> with each squad player's rating in it.</summary>
    Task<RoleFit> GetRoleFitAsync(PitchPosition position, bool inPossession, CancellationToken cancellationToken = default);
}
