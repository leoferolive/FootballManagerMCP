namespace FootballManager.Application.Status;

// The game builds MCPFM has been tried on. A patch changes what the game exposes, so a build not listed here gets a
// warning. Update this with the README's notes on tested versions whenever one is tried.
public static class KnownGameVersions
{
    public static readonly IReadOnlyList<KnownGameVersion> All =
    [
        new("27.0.0.2493426", ReadsTested: true, WritesTested: true, "Reads and changes verified (the original project's version)."),
        new("27.0.1.2494769", ReadsTested: true, WritesTested: false, "Reads verified; changes not tested yet."),
        new("27.1.1.2511875", ReadsTested: true, WritesTested: false, "Reads verified; changes not tested yet.")
    ];

    public static KnownGameVersion? Find(string? version)
    {
        return All.FirstOrDefault(known => known.Version == version);
    }
}
