using FootballManager.Domain.Targets;

namespace FootballManager.Application.Targets;

/// <summary>
/// The games the API can reach and which one is active: with several targets only one game (one with a save loaded) may be
/// connected at a time.
/// </summary>
public interface IGameTargets
{
    /// <summary>More than one target is configured, or the configuration names them: otherwise it's the single bridge as before.</summary>
    bool IsMultiTarget { get; }

    IReadOnlyList<string> Names { get; }

    /// <summary>Each target's state, probed (cached for a few seconds, dropped when a request to the game fails).</summary>
    Task<TargetsOverview> GetAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Which target a request goes to. A write (<paramref name="write"/>) always needs exactly one connected target: a target
    /// asked for is accepted only when it is that one. A read goes to the active target, or to the one asked for, which is the
    /// only way to read while two are connected.
    /// </summary>
    Task<TargetSelection> SelectAsync(string? requested, bool write, CancellationToken cancellationToken = default);

    /// <summary>
    /// Marks a request of the API's own as running on the target until disposed: a probe the game doesn't answer in time
    /// meanwhile doesn't take it for gone.
    /// </summary>
    IDisposable BeginRequest(string name);

    /// <summary>Forgets what the probes saw, e.g. after a request to the game failed.</summary>
    void Invalidate();
}

/// <summary>The target a request goes to, or why it can't go anywhere.</summary>
public record TargetSelection(string? Name, string? Problem = null);

/// <summary>The target the current request was routed to (set by the API before the request reaches the game).</summary>
public sealed class RequestTarget
{
    public string? Name { get; set; }

    /// <summary>Why no target was chosen (none connected, a conflict): what the request fails with.</summary>
    public string? Problem { get; set; }
}
