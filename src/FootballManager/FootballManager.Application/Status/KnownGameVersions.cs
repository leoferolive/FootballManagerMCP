namespace FootballManager.Application.Status;

// The game builds MCPFM has been tried on. A patch changes what the game exposes, so a build not listed here gets a
// warning. The built-in table is the default; the "KnownGameVersions" section of appsettings.json adds builds to it or
// replaces its entries, so a user can mark their own build as tested without recompiling. Update the built-in table
// with the README's notes on tested versions whenever one is tried.
public sealed class KnownGameVersions
{
    private const string DefaultConfiguredNote = "Marked as tested in the configuration.";

    private static readonly KnownGameVersion[] BuiltInEntries =
    [
        new("27.0.0.2493426", ReadsTested: true, WritesTested: true, "Reads and changes verified (the original project's version)."),
        new("27.0.1.2494769", ReadsTested: true, WritesTested: false, "Reads verified; changes not tested yet."),
        new("27.1.1.2511875", ReadsTested: true, WritesTested: false, "Reads verified; changes not tested yet."),
        new("27.2.0.2531741", ReadsTested: true, WritesTested: true,
            "Reads verified; set_tactic and continue_game verified. Tactical effectiveness needs the period context (#154)."),
        new("27.2.1.2536568", ReadsTested: true, WritesTested: true,
            "Reads verified; set_training and set_transfer_status verified (applied, read back and reverted).")
    ];

    private readonly Dictionary<string, KnownGameVersion> _byVersion;

    private KnownGameVersions(Dictionary<string, KnownGameVersion> byVersion, IReadOnlyList<string> problems)
    {
        _byVersion = byVersion;
        Problems = problems;
    }

    /// <summary>Only the built-in table.</summary>
    public static KnownGameVersions BuiltIn { get; } = Create(null);

    /// <summary>Every known build, in no particular order.</summary>
    public IReadOnlyCollection<KnownGameVersion> All => _byVersion.Values;

    /// <summary>
    /// What was wrong with the configuration, one line each; the entries concerned were left out. Reported at startup
    /// and by get_game_status, so the user hears about a typo instead of finding their build still "unknown".
    /// </summary>
    public IReadOnlyList<string> Problems { get; }

    /// <summary>
    /// The built-in table with the configured entries on top: a configured build already in the table replaces it, a
    /// new one is added. A bad entry (no version, whitespace in it, writes tested without reads, or a version listed
    /// twice, which drops both as it's unclear which one was meant) is left out and reported in Problems. It never
    /// throws: a typo in a settings file must not keep the API from starting.
    /// </summary>
    /// <param name="configured">The entries, in the order written.</param>
    /// <param name="configurationProblems">Problems found while reading the section, before the entries existed.</param>
    public static KnownGameVersions Create(
        IEnumerable<KnownGameVersionSettings>? configured,
        IEnumerable<string>? configurationProblems = null)
    {
        var keyed = (configured ?? []).Select((entry, position) => (position.ToString(), entry));

        return CreateKeyed(keyed, configurationProblems);
    }

    /// <summary>Like the other overload, naming each entry by the key the user wrote (for the problem messages).</summary>
    public static KnownGameVersions CreateKeyed(
        IEnumerable<(string Key, KnownGameVersionSettings Entry)> configured,
        IEnumerable<string>? configurationProblems = null)
    {
        var byVersion = BuiltInEntries.ToDictionary(known => known.Version, StringComparer.Ordinal);
        var problems = new List<string>(configurationProblems ?? []);
        // Every entry that names a version takes part in the duplicate check, valid or not: otherwise an invalid copy
        // would be dropped first and the other copy would still apply, though it's unclear which one was meant.
        var named = new List<(string Label, string Version, KnownGameVersionSettings Entry, bool Valid)>();
        foreach (var (key, entry) in configured)
        {
            var label = $"KnownGameVersions[{key}]";
            var version = entry.Version?.Trim();

            if (string.IsNullOrEmpty(version))
            {
                problems.Add($"{label}: Version is required.");
            }
            else if (version.Any(char.IsWhiteSpace))
            {
                problems.Add($"{label}: Version \"{version}\" must not contain whitespace.");
            }
            else if (entry.WritesTested && !entry.ReadsTested)
            {
                problems.Add($"{label}: Version \"{version}\" has WritesTested without ReadsTested.");
                named.Add((label, version, entry, Valid: false));
            }
            else
            {
                named.Add((label, version, entry, Valid: true));
            }
        }

        var repeated = named
            .GroupBy(candidate => candidate.Version, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .ToDictionary(group => group.Key, group => string.Join(", ", group.Select(candidate => candidate.Label)));

        foreach (var (version, labels) in repeated)
        {
            problems.Add($"Version \"{version}\" is listed more than once ({labels}); all of them were ignored.");
        }

        foreach (var (_, version, entry, _) in named.Where(candidate =>
                     candidate.Valid && !repeated.ContainsKey(candidate.Version)))
        {
            var note = string.IsNullOrWhiteSpace(entry.Note) ? DefaultConfiguredNote : entry.Note.Trim();

            byVersion[version] = new KnownGameVersion(version, entry.ReadsTested, entry.WritesTested, note);
        }

        return new KnownGameVersions(byVersion, problems);
    }

    public KnownGameVersion? Find(string? version)
    {
        return version is not null && _byVersion.TryGetValue(version, out var known) ? known : null;
    }
}
