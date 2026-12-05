namespace FootballManager.Tests;

/// <summary>
/// Several in-memory API hosts starting at the same moment, as they do when xUnit runs test collections in parallel.
/// Deliberately outside the GameGate collection: that collection serialises only the classes that join it, and the
/// host's logging must not depend on every test class remembering to.
/// </summary>
/// <remarks>
/// Hosts running in parallel share the process-wide Serilog <c>Log.Logger</c>, so their logs are not isolated from
/// each other. A test that captures log output must set <c>RequestLoggingOptions.Logger</c> on its own host or join a
/// serial collection.
/// </remarks>
public class ApiHostsInParallelTests
{
    [Fact]
    public async Task Hosts_starting_concurrently_do_not_trip_over_each_others_logging()
    {
        const int hosts = 8;
        using var start = new Barrier(hosts);

        // Dedicated threads: the barrier blocks each one, which on pool threads could starve the pool.
        var starts = Enumerable.Range(0, hosts).Select(_ => Task.Factory.StartNew(() =>
        {
            using var factory = new ApiFactory();
            Assert.True(start.SignalAndWait(TimeSpan.FromSeconds(30)), "Not every host reached the starting line.");
            using var client = factory.CreateClient();
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default));

        await Task.WhenAll(starts);
    }
}
