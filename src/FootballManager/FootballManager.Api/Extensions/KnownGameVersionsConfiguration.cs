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
        var entries = new List<KnownGameVersionSettings>();
        var problems = new List<string>();

        if (!section.Exists())
        {
            return KnownGameVersions.Create(entries);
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
                problems.Add($"KnownGameVersions[{entries.Count}]: unknown setting \"{setting.Key}\" ignored.");
            }

            entries.Add(child.Get<KnownGameVersionSettings>() ?? new KnownGameVersionSettings());
        }

        return KnownGameVersions.Create(entries, problems);
    }
}
