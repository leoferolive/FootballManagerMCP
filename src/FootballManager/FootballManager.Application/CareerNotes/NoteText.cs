namespace FootballManager.Application.CareerNotes;

/// <summary>The text edits of a note: append, and replacing a "## " section. Lines are joined with "\n" (the service restores the file's own line ending).</summary>
internal static class NoteText
{
    public static List<string> Lines(string text)
    {
        if (text.Length == 0)
        {
            return [];
        }

        var lines = text.Split('\n').ToList();

        // A final newline is not an extra empty line.
        if (lines[^1].Length == 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        return lines;
    }

    public static string Join(List<string> lines) => lines.Count == 0 ? string.Empty : string.Join('\n', lines) + "\n";

    public static string Normalize(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n');

    public static List<string> Append(List<string> existing, string content)
    {
        var result = new List<string>(existing);
        AddBlock(result, Lines(content));
        return result;
    }

    /// <summary>The name of a section as asked for: with or without the "## ".</summary>
    public static string SectionName(string section)
    {
        var name = section.Trim();

        while (name.StartsWith('#'))
        {
            name = name[1..];
        }

        return name.Trim();
    }

    public static List<string> ReplaceSection(List<string> existing, string section, string content, out bool created)
    {
        var name = SectionName(section);
        var body = Lines(content);

        var result = new List<string>(existing);
        var (start, end) = Find(existing, name);
        created = start < 0;

        // Content that brings its own "## " heading is taken as the whole section; otherwise the section keeps the
        // heading it has (its own spelling), or gets the one asked for.
        var heading = created ? "## " + name : existing[start];
        var block = body.Count > 0 && IsSectionHeading(body[0])
            ? body
            : new List<string> { heading, string.Empty }.Concat(TrimBlankEdges(body)).ToList();

        if (created)
        {
            AddBlock(result, block);
            return result;
        }

        result.RemoveRange(start, end - start);
        var insert = new List<string>(block);

        // Keep one blank line before whatever follows.
        if (start < result.Count)
        {
            insert.Add(string.Empty);
        }

        result.InsertRange(start, insert);
        return result;
    }

    private static List<string> TrimBlankEdges(List<string> lines)
    {
        var first = 0;
        var last = lines.Count;

        while (first < last && string.IsNullOrWhiteSpace(lines[first]))
        {
            first++;
        }

        while (last > first && string.IsNullOrWhiteSpace(lines[last - 1]))
        {
            last--;
        }

        return lines.GetRange(first, last - first);
    }

    private static void AddBlock(List<string> lines, List<string> block)
    {
        block = TrimBlankEdges(block);

        if (lines.Count > 0 && !string.IsNullOrWhiteSpace(lines[^1]))
        {
            lines.Add(string.Empty);
        }

        lines.AddRange(block);
    }

    private static (char Marker, int Length) FenceRun(string trimmed)
    {
        if (trimmed.Length == 0 || (trimmed[0] != '`' && trimmed[0] != '~'))
        {
            return ('\0', 0);
        }

        var length = 0;

        while (length < trimmed.Length && trimmed[length] == trimmed[0])
        {
            length++;
        }

        return (trimmed[0], length);
    }

    private static bool IsSectionHeading(string line) => line.StartsWith("## ", StringComparison.Ordinal) || line.TrimEnd() == "##";

    private static bool IsAnyTopHeading(string line) => line.StartsWith("# ", StringComparison.Ordinal) || IsSectionHeading(line);

    // [start, end) of the section whose "## " heading is name (not inside a code fence); the section runs to the next
    // "# " or "## " heading, or to the end. (-1, -1) when there is none.
    private static (int Start, int End) Find(List<string> lines, string name)
    {
        var fence = '\0';
        var fenceLength = 0;
        var start = -1;

        for (var i = 0; i < lines.Count; i++)
        {
            var trimmed = lines[i].TrimStart();

            var (marker, length) = FenceRun(trimmed);

            if (length >= 3)
            {
                if (fence == '\0')
                {
                    fence = marker;
                    fenceLength = length;
                    continue;
                }

                // Only a fence of the same character, at least as long as the opening one, closes the block.
                if (marker == fence && length >= fenceLength && trimmed.Skip(length).All(char.IsWhiteSpace))
                {
                    fence = '\0';
                }

                continue;
            }

            if (fence != '\0' || !IsAnyTopHeading(lines[i]))
            {
                continue;
            }

            if (start >= 0)
            {
                return (start, i);
            }

            if (IsSectionHeading(lines[i]) && string.Equals(SectionName(lines[i]), name, StringComparison.OrdinalIgnoreCase))
            {
                start = i;
            }
        }

        return start >= 0 ? (start, lines.Count) : (-1, -1);
    }
}
