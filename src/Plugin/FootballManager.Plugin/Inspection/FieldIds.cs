using SI.Bindable.Reference.Core;

namespace FootballManager.Plugin.Inspection;

// The id a name has in one of the game's identifier sets, for names that more than one set shares ("Date" is a property
// and also a context), which is why the API can't use the plain name and sends "#<id>". Read only. A name the set
// lacks, or that two ids in it share, answers null; the match is exact, case included.
internal static class FieldIds
{
    public static Dictionary<string, uint?> Describe(string? set, string? names)
    {
        var wanted = (names ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().ToList();

        if (wanted.Count == 0)
        {
            throw new ArgumentException("Name the names to look up: set=property&names=Date,IndividualTrainingType.");
        }

        var entries = set switch
        {
            null or "" or "property" => Entries(PropertyIdentifierSet.Instance.m_idToInfo),
            "reference" => Entries(ReferenceIdentifierSet.Instance.m_idToInfo),
            "context" => Entries(ContextIdentifierSet.Instance.m_idToInfo),
            _ => throw new ArgumentException($"Unknown set '{set}': property, reference or context.")
        };

        var idsByName = entries.GroupBy(entry => entry.Name, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Select(entry => entry.Id).Distinct().ToList(), StringComparer.Ordinal);

        return wanted.ToDictionary(
            name => name,
            name => idsByName.TryGetValue(name, out var ids) && ids.Count == 1 ? (uint?)ids[0] : null);
    }

    private static List<(uint Id, string Name)> Entries<TInfo>(Il2CppSystem.Collections.Generic.Dictionary<uint, TInfo> map)
        where TInfo : IdentifierInfo
    {
        var entries = new List<(uint Id, string Name)>();

        foreach (var pair in map)
        {
            entries.Add((pair.Key, pair.Value.Name));
        }

        return entries;
    }
}
