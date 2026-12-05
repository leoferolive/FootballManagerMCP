namespace FootballManager.Api.Extensions;

/// <summary>
/// The lock that lets one API request reach the game at a time. Registered as a singleton, so a container (one API
/// process, or one test host) has exactly one, however many times the middleware is added.
/// </summary>
public sealed class GameGate
{
    private readonly SemaphoreSlim _semaphore = new(1, 1);

    /// <summary>Waits for the game's turn.</summary>
    public Task WaitAsync(CancellationToken cancellationToken) => _semaphore.WaitAsync(cancellationToken);

    /// <summary>Takes the turn only if the game is free right now.</summary>
    public Task<bool> TryEnterAsync(CancellationToken cancellationToken) => _semaphore.WaitAsync(0, cancellationToken);

    /// <summary>Gives the turn back.</summary>
    public void Release() => _semaphore.Release();
}
