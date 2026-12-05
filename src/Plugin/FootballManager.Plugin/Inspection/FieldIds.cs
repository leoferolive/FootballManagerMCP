using SI.Bindable.Reference.Core;

namespace FootballManager.Plugin.Inspection;

// The id a name has in one of the game's identifier sets, for names that more than one set shares ("Date" is a property
// and also a context), which is why the API can't use the plain name and sends "#<id>". Read only. The answer is
//   {"ids": {"Date": 1131498817, "Nope": null}, "ambiguous": ["Twice"]}
// where a name the set lacks is null in ids, and one that two ids in the set share is null there too and also listed in
// ambiguous: the two are different things to act on. The match is exact, case included.
internal static class FieldIds
{
    public static Dictionary<string, object> Describe(string? set, string? names)
    {
        var wanted = (names ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToHashSet(StringComparer.Ordinal);

        if (wanted.Count == 0)
        {
            throw new ArgumentException("Name the names to look up: set=property&names=Date,IndividualTrainingType.");
        }

        var entries = set switch
        {
            null or "" or "property" => IdentifierCatalog.Entries(PropertyIdentifierSet.Instance.m_idToInfo),
            "reference" => IdentifierCatalog.Entries(ReferenceIdentifierSet.Instance.m_idToInfo),
            "context" => IdentifierCatalog.Entries(ContextIdentifierSet.Instance.m_idToInfo),
            _ => throw new ArgumentException($"Unknown set '{set}': property, reference or context.")
        };

        // One pass over the set, keeping only what was asked for.
        var found = new Dictionary<string, List<uint>>(StringComparer.Ordinal);

        foreach (var (id, name) in entries)
        {
            if (!wanted.Contains(name))
            {
                continue;
            }

            if (!found.TryGetValue(name, out var ids))
            {
                found[name] = ids = [];
            }

            if (!ids.Contains(id))
            {
                ids.Add(id);
            }
        }

        var ambiguous = found.Where(pair => pair.Value.Count > 1).Select(pair => pair.Key).OrderBy(name => name, StringComparer.Ordinal).ToList();

        return new Dictionary<string, object>
        {
            ["ids"] = wanted.ToDictionary(name => name, name => found.TryGetValue(name, out var ids) && ids.Count == 1 ? (uint?)ids[0] : null),
            ["ambiguous"] = ambiguous
        };
    }
}
