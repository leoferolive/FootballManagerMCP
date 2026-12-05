using Mapster;

namespace FootballManager.Infrastructure.Mappings;

/// <summary>
/// Registers the Infrastructure Mapster maps into <see cref="TypeAdapterConfig.GlobalSettings"/> exactly once per
/// process. Mapster's NewConfig/Map/Ignore mutate the settings without locks, so the Lazy keeps parallel hosts from
/// racing. Compiling is left to the host's own setup, once every assembly's maps are in.
/// </summary>
public static class MapsterSetup
{
    private static readonly Lazy<bool> Registered = new(Register, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Registers the Infrastructure maps on the first call; later calls (any thread) only wait for it.</summary>
    public static void Ensure() => _ = Registered.Value;

    private static bool Register()
    {
        new MappingConfig().Register(TypeAdapterConfig.GlobalSettings);
        return true;
    }
}
