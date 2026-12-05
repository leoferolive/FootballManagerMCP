namespace McpServer.Autostart;

/// <summary>
/// A named mutex in the session namespace (Local\), shared by every MCP server the user's clients start. A mutex belongs
/// to the thread that took it, so a dedicated thread waits for it and releases it, whatever thread disposes the lease.
/// </summary>
public sealed class NamedMutexStartLock(string name) : IApiStartLock
{
    /// <summary>One lock per API port: APIs on different ports don't compete.</summary>
    public static string NameFor(Uri apiUrl) => $@"Local\MCPFM.ApiLauncher.{apiUrl.Port}";

    public Task<IAsyncDisposable?> AcquireAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        var acquired = new TaskCompletionSource<IAsyncDisposable?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new ManualResetEventSlim(false);

        var thread = new Thread(() =>
        {
            using var mutex = new Mutex(false, name);
            bool held;
            try
            {
                held = mutex.WaitOne(timeout);
            }
            catch (AbandonedMutexException)
            {
                // The previous owner died holding it (an MCP server killed while starting the API): we own it now.
                held = true;
            }

            if (!held)
            {
                acquired.TrySetResult(null);
                return;
            }

            if (!acquired.TrySetResult(new Lease(release)))
            {
                // The caller gave up (cancelled) while waiting.
                mutex.ReleaseMutex();
                return;
            }

            release.Wait();
            mutex.ReleaseMutex();
        })
        { IsBackground = true, Name = "MCPFM-api-start-lock" };
        thread.Start();

        var registration = cancellationToken.Register(() => acquired.TrySetCanceled(cancellationToken));
        _ = acquired.Task.ContinueWith(_ => registration.Dispose(), TaskScheduler.Default);
        return acquired.Task;
    }

    private sealed class Lease(ManualResetEventSlim release) : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            release.Set();
            return ValueTask.CompletedTask;
        }
    }
}
