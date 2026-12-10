using FootballManager.Domain.Promises;

namespace FootballManager.Application.Interfaces;

/// <summary>
/// Reads the promises the user's manager has made and the squad's concerns in the running game. Throws
/// <see cref="Exceptions.GameUnavailableException"/> when the game can't be reached.
/// </summary>
public interface IPromisesGameClient
{
    /// <param name="includeCompleted">Also the promises the game lists as completed.</param>
    /// <param name="includeConcerns">Also each squad player's concerns (one more game read of the whole squad).</param>
    Task<PromiseReport> GetPromisesAsync(bool includeCompleted, bool includeConcerns, CancellationToken cancellationToken = default);
}
