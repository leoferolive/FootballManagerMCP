using FootballManager.Domain.Status;

namespace FootballManager.Application.Interfaces;

/// <summary>
/// Reads where the game stands. Unlike the other clients it never throws when the game can't be reached: a closed
/// game or a plugin that doesn't answer is what it reports.
/// </summary>
public interface IStatusGameClient
{
    Task<GameReadings> ReadAsync(CancellationToken cancellationToken = default);
}
