using FluentResults;
using FootballManager.Application.ResultErrors;
using FootballManager.Domain.Teams;

namespace FootballManager.Application.Services;

/// <summary>Reads the optional sections a caller names (the tool's own English keys, in any case); anything else is refused with the list of what's allowed.</summary>
public static class OppositionSectionNames
{
    public const string ParameterName = "include";

    public static string Allowed { get; } = string.Join(", ", Enum.GetNames<OppositionSections>().Where(name => name != nameof(OppositionSections.None))
        .Select(name => char.ToLowerInvariant(name[0]) + name[1..]));

    public static Result<OppositionSections> Parse(IEnumerable<string>? names)
    {
        var sections = OppositionSections.None;
        var errors = new List<string>();

        // A section per value, or several in one ("expectedLineup,tactics"): split here, matched by name below.
        foreach (var name in (names ?? []).SelectMany(n => n.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)))
        {
            // Matched by name: Enum.TryParse would also take a number ("3").
            if (Enum.GetNames<OppositionSections>().FirstOrDefault(n => n != nameof(OppositionSections.None)
                                                                        && n.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } known)
            {
                sections |= Enum.Parse<OppositionSections>(known);
            }
            else
            {
                errors.Add($"'{name}' isn't a section. Use any of: {Allowed}.");
            }
        }

        return errors.Count > 0
            ? Result.Fail<OppositionSections>(new ValidationError(ParameterName, errors))
            : Result.Ok(sections);
    }
}
