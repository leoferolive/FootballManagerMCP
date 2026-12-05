using FootballManager.Domain.Status;

namespace FootballManager.Application.Interfaces;

/// <summary>
/// Checks the ids MCPFM sends to the game against the game's own names. Like <see cref="IStatusGameClient"/> it never
/// throws because of the game: a closed game answers null.
/// </summary>
public interface IGameIdsClient
{
    /// <param name="refresh">Ask the game again instead of using what was resolved before (after a game patch).</param>
    Task<IdReport?> CheckAsync(bool refresh, CancellationToken cancellationToken = default);
}
