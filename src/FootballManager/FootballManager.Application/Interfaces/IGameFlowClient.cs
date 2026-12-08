using FootballManager.Domain.Flow;

namespace FootballManager.Application.Interfaces;

/// <summary>
/// Reads where the game's flow stands and presses its Continue button. Throws
/// <see cref="Exceptions.GameUnavailableException"/> when the game can't be reached at all; a single value the game
/// doesn't answer is left null in the snapshot instead.
/// </summary>
public interface IGameFlowClient
{
    Task<FlowSnapshot> ReadAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Presses Continue once, as the user's click would. Throws <see cref="Exceptions.GameRejectedException"/> when the
    /// plugin's own write guard or the game refuses (a match, a state off its allow-list, no save).
    /// </summary>
    Task PressAsync(CancellationToken cancellationToken = default);
}
