using FootballManager.Infrastructure.Dtos;

namespace FootballManager.Infrastructure.Clients;

// A value the game left unanswered (timed out or rejected) is missing, not empty or zero: it is said in the warnings, by
// the property's path, whatever the language the game runs in.
internal static class UnansweredReads
{
    /// <summary>The paths of the record the game left pending or rejected.</summary>
    public static List<string> Paths<TValues>(BridgeRecordDto<TValues> record) where TValues : new()
    {
        return [.. (record.Pending ?? []).Concat(record.Errors?.Keys ?? Enumerable.Empty<string>()).Distinct()];
    }

    /// <summary>Warns, once per path, that part of <paramref name="what"/> (a section, a name) is missing; true when any was.</summary>
    public static bool Warn(List<string> warnings, string what, IEnumerable<string> paths)
    {
        var any = false;

        foreach (var path in paths.Distinct())
        {
            warnings.Add($"The game left {path} unanswered: {what} is missing, not empty; ask again in a moment.");
            any = true;
        }

        return any;
    }

    public static bool Warn<TValues>(List<string> warnings, string what, BridgeRecordDto<TValues> record) where TValues : new()
    {
        return Warn(warnings, what, Paths(record));
    }
}
