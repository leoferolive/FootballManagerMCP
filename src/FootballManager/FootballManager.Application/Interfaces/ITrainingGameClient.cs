using FootballManager.Domain.Training;

namespace FootballManager.Application.Interfaces;

/// <summary>
/// Reads and changes the team's training in the running game. Throws <see cref="Exceptions.GameUnavailableException"/>
/// when the game can't be reached, and <see cref="Exceptions.GameRejectedException"/> when it refuses a change.
/// </summary>
public interface ITrainingGameClient
{
    /// <summary>
    /// Throws <see cref="Exceptions.GameIncompatibleException"/> when the game has no name for an id a training change
    /// sends, as every change does. A plan asks first, so a dry run doesn't promise what applying would refuse.
    /// </summary>
    Task EnsureWritableAsync(CancellationToken cancellationToken = default);

    /// <summary>This week's and next week's schedule, the session types, and each player's own training.</summary>
    Task<TrainingOverview> GetTrainingAsync(CancellationToken cancellationToken = default);

    /// <summary>Sets a player's additional focus (-1 for none), as his focus dropdown does.</summary>
    Task SetFocusAsync(int playerId, long focus, CancellationToken cancellationToken = default);

    /// <summary>The positions, with their in-possession roles, a player's individual training offers.</summary>
    Task<List<PositionChoice>> GetPositionChoicesAsync(int playerId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sets a player's training position and in-possession role, as his position dropdown does: an FM code and a role
    /// key from <see cref="GetPositionChoicesAsync"/>, or "match" (no role) for what he plays in matches.
    /// </summary>
    Task SetPositionAsync(int playerId, string position, string? role, CancellationToken cancellationToken = default);

    /// <summary>Sets a player's out-of-possession training role (50 for none), as his role dropdown does.</summary>
    Task SetOutOfPossessionRoleAsync(int playerId, long role, CancellationToken cancellationToken = default);

    /// <summary>Sets a player's training intensity, or rests him, as his intensity dropdown does.</summary>
    Task SetIntensityAsync(int playerId, long intensity, CancellationToken cancellationToken = default);

    /// <summary>
    /// Replaces the session at <paramref name="slot"/> on <paramref name="date"/> (one of the read weeks' days), which
    /// holds <paramref name="current"/>, as editing the session's card in the calendar does.
    /// </summary>
    Task SetSessionAsync(string date, int slot, int current, int session, CancellationToken cancellationToken = default);
}
