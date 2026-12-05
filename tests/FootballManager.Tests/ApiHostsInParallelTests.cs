namespace FootballManager.Tests;

/// <summary>
/// Several in-memory API hosts starting at the same moment, as they do when xUnit runs test collections in parallel.
/// Deliberately outside the GameGate collection: that collection serialises only the classes that join it, and the
/// host's logging must not depend on every test class remembering to.
/// </summary>
public class ApiHostsInParallelTests
{
    [Fact]
    public async Task Hosts_starting_concurrently_do_not_trip_over_each_others_logging()
    {
        const int hosts = 8;
        using var start = new Barrier(hosts);

        var starts = Enumerable.Range(0, hosts).Select(_ => Task.Run(() =>
        {
            using var factory = new ApiFactory();
            start.SignalAndWait();
            using var client = factory.CreateClient();
        }));

        await Task.WhenAll(starts);
    }
}
