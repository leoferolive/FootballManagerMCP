using FluentResults;
using FootballManager.Application.ResultErrors;
using FootballManager.Domain.Players;

namespace FootballManager.Application.Services;

/// <summary>Reads the stat groups a caller names, by their English names in any case; anything else is refused with the list of what's allowed.</summary>
public static class StatGroupNames
{
    public const string ParameterName = "statGroups";

    public static string Allowed { get; } = string.Join(", ", Enum.GetNames<PlayerStatGroup>().Select(name => name.ToLowerInvariant()));

    public static Result<List<PlayerStatGroup>> Parse(IEnumerable<string>? names)
    {
        var groups = new List<PlayerStatGroup>();
        var errors = new List<string>();

        foreach (var name in (names ?? []).Select(n => n.Trim()))
        {
            // Matched by name: Enum.TryParse would also take a number ("3") or a list ("shooting,creating").
            if (Enum.GetNames<PlayerStatGroup>().FirstOrDefault(n => n.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } known)
            {
                var group = Enum.Parse<PlayerStatGroup>(known);

                if (!groups.Contains(group))
                {
                    groups.Add(group);
                }
            }
            else
            {
                errors.Add($"'{name}' isn't a stat group. Use any of: {Allowed}.");
            }
        }

        return errors.Count > 0
            ? Result.Fail<List<PlayerStatGroup>>(new ValidationError(ParameterName, errors))
            : Result.Ok(groups);
    }
}
