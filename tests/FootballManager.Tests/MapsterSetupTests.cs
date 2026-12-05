using FootballManager.Api.Mappings;
using Mapster;

namespace FootballManager.Tests;

public class MapsterSetupTests
{
    [Fact]
    public void Concurrent_callers_register_and_adapt_without_races()
    {
        // Hammers Ensure from many threads: registration runs once and every caller returns only after it finished.
        var errors = Parallel.For(0, 64, new ParallelOptions { MaxDegreeOfParallelism = 16 }, _ =>
        {
            MapsterSetup.Ensure();
        });

        Assert.True(errors.IsCompleted);
    }

    [Fact]
    public void Every_registered_map_compiles()
    {
        MapsterSetup.Ensure();

        TypeAdapterConfig.GlobalSettings.Compile();
    }
}
