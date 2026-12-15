using System.Text.RegularExpressions;
using FluentResults;
using FootballManager.Application.ResultErrors;

namespace FootballManager.Application.CareerNotes;

/// <summary>
/// Turns save / season / topic into a file under the notes root, and nothing else: a name is one plain path segment
/// (no separators, no "..", no drive or absolute path), the file is always "&lt;topic&gt;.md", and neither the
/// folders nor the file may be links (symlinks, junctions) that could lead out of the root.
/// </summary>
internal static partial class CareerNotesPaths
{
    public const string Extension = ".md";
    public const string DefaultTopic = "INDICE";

    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
        "COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
        // Windows also treats the superscript digits as device numbers.
        "COM\u00B9", "COM\u00B2", "COM\u00B3", "LPT\u00B9", "LPT\u00B2", "LPT\u00B3"
    };

    // Starts with a letter or digit (so never a dot, hence never ".." or a hidden folder such as .git).
    [GeneratedRegex(@"^[\p{L}\p{N}][\p{L}\p{N} _.()'+,&-]*$")]
    private static partial Regex SafeName();

    public sealed record Located(string FullPath, string RelativePath);

    public static Result<string> ValidateName(string property, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return Result.Fail(new ValidationError(property, [$"{property} is required."]));
        }

        var name = value.Trim();

        if (name.Length > 100 || !SafeName().IsMatch(name) || name.Contains("..", StringComparison.Ordinal)
            || name.EndsWith('.') || name.EndsWith(' ') || IsReserved(name))
        {
            return Result.Fail(new ValidationError(property,
                [$"'{value}' isn't a valid {property}: use a plain name (letters, digits, spaces, - _ . ( ) ' + , &), at most 100 characters, " +
                 "with no folders (/ or \\), no '..', no drive or absolute path, and not starting with a dot."]));
        }

        return Result.Ok(name);
    }

    // "CON", "con.md", "CON .x": Windows ignores what follows the first dot and the spaces before it.
    private static bool IsReserved(string name) => ReservedNames.Contains(name.Split('.')[0].TrimEnd(' '));

    /// <summary>The topic without its ".md", defaulting to INDICE.</summary>
    public static Result<string> NormalizeTopic(string? topic)
    {
        var name = string.IsNullOrWhiteSpace(topic) ? DefaultTopic : topic.Trim();

        if (name.EndsWith(Extension, StringComparison.OrdinalIgnoreCase))
        {
            name = name[..^Extension.Length];
        }

        return ValidateName("topic", name);
    }

    public static Result<string> Folder(string root, string? save, string? season, out string relative)
    {
        relative = string.Empty;
        var rootFull = Path.GetFullPath(root);
        var parts = new List<string>();

        if (save is not null)
        {
            var s = ValidateName("save", save);

            if (s.IsFailed)
            {
                return s.ToResult<string>();
            }

            parts.Add(s.Value);
        }

        if (season is not null)
        {
            var s = ValidateName("season", season);

            if (s.IsFailed)
            {
                return s.ToResult<string>();
            }

            parts.Add(s.Value);
        }

        var full = Path.GetFullPath(Path.Combine([rootFull, .. parts]));

        if (!IsInside(rootFull, full))
        {
            return Result.Fail(new ValidationError("path", ["The path leaves the notes folder."]));
        }

        var link = FindLink(rootFull, parts);

        if (link is not null)
        {
            return Result.Fail(new ValidationError("path", [$"'{link}' is a link (symlink or junction); notes can't go through links."]));
        }

        relative = string.Join('/', parts);
        return Result.Ok(full);
    }

    public static Result<Located> File(string root, string? save, string? season, string? topic)
    {
        if (string.IsNullOrWhiteSpace(save))
        {
            return Result.Fail(new ValidationError("save", ["save is required."]));
        }

        var name = NormalizeTopic(topic);

        if (name.IsFailed)
        {
            return name.ToResult<Located>();
        }

        var folder = Folder(root, save, string.IsNullOrWhiteSpace(season) ? null : season, out var relativeFolder);

        if (folder.IsFailed)
        {
            return folder.ToResult<Located>();
        }

        var fileName = name.Value + Extension;
        var full = Path.Combine(folder.Value, fileName);
        var rootFull = Path.GetFullPath(root);

        if (!IsInside(rootFull, full))
        {
            return Result.Fail(new ValidationError("path", ["The path leaves the notes folder."]));
        }

        if (IsLink(full))
        {
            return Result.Fail(new ValidationError("path", [$"'{fileName}' is a link; notes can't go through links."]));
        }

        return Result.Ok(new Located(full, relativeFolder + "/" + fileName));
    }

    public static bool IsLink(string path)
    {
        try
        {
            var attributes = System.IO.File.GetAttributes(path);
            return (attributes & FileAttributes.ReparsePoint) != 0;
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return false;
        }
    }

    private static bool IsInside(string rootFull, string full)
    {
        var rootWithSeparator = Path.TrimEndingDirectorySeparator(rootFull) + Path.DirectorySeparatorChar;
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return full.StartsWith(rootWithSeparator, comparison);
    }

    // The first existing folder below the root that is a link, if any.
    private static string? FindLink(string rootFull, List<string> parts)
    {
        var current = rootFull;

        foreach (var part in parts)
        {
            current = Path.Combine(current, part);

            if (IsLink(current))
            {
                return part;
            }
        }

        return null;
    }
}
