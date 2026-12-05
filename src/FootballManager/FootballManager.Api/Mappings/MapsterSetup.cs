using Mapster;

namespace FootballManager.Api.Mappings;

/// <summary>
/// Registers the Mapster maps (Api and Infrastructure) into <see cref="TypeAdapterConfig.GlobalSettings"/> exactly once
/// per process. Mapster's NewConfig/Map/Ignore mutate the settings without locks, so registering from every host
/// (parallel WebApplicationFactory hosts in tests) raced; a Lazy makes concurrent callers wait for the one registration.
/// </summary>
public static class MapsterSetup
{
    private static readonly Lazy<bool> Registered = new(Register, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Registers and compiles the global maps on the first call; later calls (any thread) only wait for it.</summary>
    public static void Ensure() => _ = Registered.Value;

    private static bool Register()
    {
        var config = TypeAdapterConfig.GlobalSettings;
        new MappingConfig().Register(config);
        new Infrastructure.Mappings.MappingConfig().Register(config);
        // Compiles every registered map up front: a broken map fails at start, and the compiled adapters are
        // published before concurrent requests Adapt.
        config.Compile();
        return true;
    }
}
