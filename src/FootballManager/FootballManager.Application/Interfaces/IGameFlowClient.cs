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
    /// Presses Continue once, as the user's click would, telling the plugin the date the click was decided on
    /// (<paramref name="expectDate"/>) and the Continue state it was decided in (<paramref name="expectState"/>): the plugin refuses the click if either moved by then; a plugin without that rule ignores the extra parameter. Throws <see cref="Exceptions.GameRejectedException"/> when the
    /// plugin's own write guard or the game refuses (a match, a state off its allow-list, no save).
    /// </summary>
    Task PressAsync(string? expectDate, string? expectState, CancellationToken cancellationToken = default);
}
