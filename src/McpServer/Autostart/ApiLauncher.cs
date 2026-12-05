using System.Net;

namespace McpServer.Autostart;

public enum ApiLaunchOutcome
{
    /// <summary>The API was already answering (possibly started by another MCP server a moment ago).</summary>
    AlreadyRunning,

    /// <summary>This process started it and it answered.</summary>
    Started,

    /// <summary>It couldn't be started, or never answered; <see cref="ApiLaunchResult.Reason"/> says why.</summary>
    Failed
}

public sealed record ApiLaunchResult(ApiLaunchOutcome Outcome, string? Reason = null)
{
    public bool Running => Outcome != ApiLaunchOutcome.Failed;
}

/// <summary>Makes sure the API is running, starting it if allowed.</summary>
public interface IApiLauncher
{
    /// <summary>Whether this server is allowed to start the API (MCPFM_API_AUTOSTART).</summary>
    bool Enabled { get; }

    Task<ApiLaunchResult> EnsureRunningAsync(CancellationToken cancellationToken);
}

/// <summary>An answer from GET /health. Version is the API's X-MCPFM-Version header (null from an API that predates it).</summary>
public sealed record ApiHealth(bool Healthy, string? Version);

public interface IApiHealthProbe
{
    Task<ApiHealth> CheckAsync(CancellationToken cancellationToken);
}

/// <summary>A lock shared by every MCP server of this Windows session, so that only one of them starts the API.</summary>
public interface IApiStartLock
{
    /// <summary>Waits for the lock; null when it wasn't free within the timeout. Dispose the result to release it.</summary>
    Task<IAsyncDisposable?> AcquireAsync(TimeSpan timeout, CancellationToken cancellationToken);
}

public interface IApiProcessStarter
{
    /// <summary>Starts the command detached (it must outlive this process, with no handle shared with it).</summary>
    IStartedApiProcess Start(ApiLaunchCommand command);
}

public interface IStartedApiProcess : IDisposable
{
    int Id { get; }

    bool HasExited { get; }

    /// <summary>Where the process's output goes, for the error text.</summary>
    string? LogPath { get; }
}

/// <summary>
/// Starts the API on demand, as one separate process shared by every MCP server. The API can't live inside an MCP
/// server: its "one request to the game at a time" lock is per process, and Claude Code and Claude Desktop each run
/// their own MCP server.
/// Safe against two MCP servers starting together: health check, take the session-wide lock, check again, only then start.
/// </summary>
public sealed class ApiLauncher(
    ApiAutostartOptions options,
    Uri apiUrl,
    IApiHealthProbe probe,
    IApiStartLock startLock,
    IApiProcessStarter starter,
    Func<ApiLaunchCommand> resolveCommand,
    Action<string> log) : IApiLauncher
{
    /// <summary>How long to wait for another MCP server that holds the lock (it may be waiting for the API itself).</summary>
    public TimeSpan LockTimeout { get; init; } = TimeSpan.FromSeconds(150);

    public TimeSpan PollInterval { get; init; } = TimeSpan.FromMilliseconds(250);

    /// <summary>After a failed start, calls within this time get the same failure without trying again.</summary>
    public TimeSpan FailureCooldown { get; init; } = TimeSpan.FromSeconds(20);

    private readonly SemaphoreSlim _inProcess = new(1, 1);
    private DateTime _failedAt = DateTime.MinValue;
    private ApiLaunchResult? _lastFailure;

    public bool Enabled => options.Enabled;

    public async Task<ApiLaunchResult> EnsureRunningAsync(CancellationToken cancellationToken)
    {
        if (!options.Enabled)
        {
            return new ApiLaunchResult(ApiLaunchOutcome.Failed, $"Auto-start is off ({ApiAutostartOptions.AutostartSetting} is not true).");
        }

        // Parallel tool calls in this process wait here rather than each racing for the session-wide lock.
        await _inProcess.WaitAsync(cancellationToken);
        try
        {
            if ((await probe.CheckAsync(cancellationToken)).Healthy)
            {
                return new ApiLaunchResult(ApiLaunchOutcome.AlreadyRunning);
            }

            if (_lastFailure is not null && DateTime.UtcNow - _failedAt < FailureCooldown)
            {
                return _lastFailure;
            }

            var result = await StartAsync(cancellationToken);
            if (result.Running)
            {
                _lastFailure = null;
            }
            else
            {
                _lastFailure = result;
                _failedAt = DateTime.UtcNow;
            }

            return result;
        }
        finally
        {
            _inProcess.Release();
        }
    }

    private async Task<ApiLaunchResult> StartAsync(CancellationToken cancellationToken)
    {
        if (!IsLocal(apiUrl))
        {
            return Fail($"MCPFM_API_URL points to {apiUrl.Host}, which isn't this machine: the API there has to be started by hand.");
        }

        IAsyncDisposable? lease = await startLock.AcquireAsync(LockTimeout, cancellationToken);
        if (lease is null)
        {
            return Fail($"Another MCP server has been starting the API for more than {LockTimeout.TotalSeconds:0} seconds.");
        }

        await using (lease)
        {
            // The server that held the lock before us may have done the job.
            if ((await probe.CheckAsync(cancellationToken)).Healthy)
            {
                return new ApiLaunchResult(ApiLaunchOutcome.AlreadyRunning);
            }

            ApiLaunchCommand command;
            try
            {
                command = resolveCommand();
            }
            catch (InvalidOperationException exception)
            {
                return Fail(exception.Message);
            }

            log($"MCPFM: the API isn't answering on {apiUrl}; starting it ({command.Description}).");

            IStartedApiProcess process;
            try
            {
                process = starter.Start(command);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                return Fail($"Starting the API failed: {exception.Message}");
            }

            using var _ = process;
            var deadline = DateTime.UtcNow + command.StartupTimeout;
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if ((await probe.CheckAsync(cancellationToken)).Healthy)
                {
                    log($"MCPFM: the API answered (process {process.Id}).");
                    return new ApiLaunchResult(ApiLaunchOutcome.Started);
                }

                if (process.HasExited)
                {
                    return Fail($"The API process {process.Id} exited before answering." + LogHint(process));
                }

                if (DateTime.UtcNow >= deadline)
                {
                    return Fail($"The API (process {process.Id}) didn't answer on {apiUrl} within {command.StartupTimeout.TotalSeconds:0} seconds." + LogHint(process));
                }

                await Task.Delay(PollInterval, cancellationToken);
            }
        }
    }

    private ApiLaunchResult Fail(string reason)
    {
        log("MCPFM: " + reason);
        return new ApiLaunchResult(ApiLaunchOutcome.Failed, reason);
    }

    private static string LogHint(IStartedApiProcess process) =>
        process.LogPath is null ? "" : $" Its output is in {process.LogPath}.";

    private static bool IsLocal(Uri url) =>
        url.IsLoopback || string.Equals(url.Host, "localhost", StringComparison.OrdinalIgnoreCase)
        || (IPAddress.TryParse(url.Host.Trim('[', ']'), out var address) && IPAddress.IsLoopback(address));
}
