using FootballManager.Application.Status;

namespace FootballManager.Api.Extensions;

/// <summary>
/// Reads the "KnownGameVersions" section. The binder alone would silently ignore a section written as an object
/// (KnownGameVersions__Version=...) or a misspelled setting (WriteTested), leaving the user's build "unknown" with no
/// hint why; reading it by hand lets those be reported.
/// </summary>
public static class KnownGameVersionsConfiguration
{
    private static readonly string[] Settings =
        [nameof(KnownGameVersionSettings.Version), nameof(KnownGameVersionSettings.ReadsTested),
         nameof(KnownGameVersionSettings.WritesTested), nameof(KnownGameVersionSettings.Note)];

    public static KnownGameVersions Read(IConfiguration configuration)
    {
        var section = configuration.GetSection("KnownGameVersions");
        var entries = new List<(string Key, KnownGameVersionSettings Entry)>();
        var problems = new List<string>();

        if (!section.Exists())
        {
            return KnownGameVersions.BuiltIn;
        }

        foreach (var child in section.GetChildren().OrderBy(child => int.TryParse(child.Key, out var index) ? index : int.MaxValue))
        {
            if (!int.TryParse(child.Key, out _))
            {
                problems.Add($"KnownGameVersions must be a list, but \"{child.Key}\" isn't an item number (use KnownGameVersions__0__Version).");
                continue;
            }

            foreach (var setting in child.GetChildren().Where(setting => !Settings.Contains(setting.Key, StringComparer.OrdinalIgnoreCase)))
            {
                problems.Add($"KnownGameVersions[{child.Key}]: unknown setting \"{setting.Key}\" ignored.");
            }

            try
            {
                entries.Add((child.Key, child.Get<KnownGameVersionSettings>() ?? new KnownGameVersionSettings()));
            }
            catch (InvalidOperationException error)
            {
                // A value that isn't a boolean ("yes") makes the binder throw; it mustn't keep the API from starting.
                problems.Add($"KnownGameVersions[{child.Key}]: {error.Message}");
            }
        }

        return KnownGameVersions.CreateKeyed(entries, problems);
    }
}
