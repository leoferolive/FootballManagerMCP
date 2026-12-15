using System.Text;

namespace FootballManager.Application.CareerNotes;

/// <summary>A small unified diff of two texts (by line), for the dry run of a note write.</summary>
internal static class NoteDiff
{
    private const int Context = 3;

    // Above this many cells the middle of the file is shown as replaced as a block, not matched line by line.
    private const long MaxCells = 4_000_000;

    private enum Op { Same, Add, Remove }

    public static string Create(IReadOnlyList<string> before, IReadOnlyList<string> after, string beforeName, string afterName)
    {
        var script = Script(before, after);

        if (script.All(e => e.Op == Op.Same))
        {
            return string.Empty;
        }

        var builder = new StringBuilder();
        builder.Append("--- ").Append(beforeName).Append('\n').Append("+++ ").Append(afterName).Append('\n');

        var index = 0;

        while (index < script.Count)
        {
            if (script[index].Op == Op.Same)
            {
                index++;
                continue;
            }

            var start = Math.Max(0, index - Context);
            var end = index;

            // Extend while the next change is within 2*Context lines.
            while (end < script.Count)
            {
                if (script[end].Op != Op.Same)
                {
                    end++;
                    continue;
                }

                var next = end;

                while (next < script.Count && script[next].Op == Op.Same)
                {
                    next++;
                }

                if (next < script.Count && next - end <= 2 * Context)
                {
                    end = next;
                    continue;
                }

                break;
            }

            var stop = Math.Min(script.Count, end + Context);
            WriteHunk(builder, script, start, stop);
            index = stop;
        }

        return builder.ToString().TrimEnd('\n');
    }

    private static void WriteHunk(StringBuilder builder, List<(Op Op, string Line)> script, int start, int stop)
    {
        var oldStart = 1;
        var newStart = 1;

        for (var i = 0; i < start; i++)
        {
            if (script[i].Op != Op.Add)
            {
                oldStart++;
            }

            if (script[i].Op != Op.Remove)
            {
                newStart++;
            }
        }

        var oldCount = script.Skip(start).Take(stop - start).Count(e => e.Op != Op.Add);
        var newCount = script.Skip(start).Take(stop - start).Count(e => e.Op != Op.Remove);
        builder.Append($"@@ -{oldStart},{oldCount} +{newStart},{newCount} @@\n");

        for (var i = start; i < stop; i++)
        {
            var prefix = script[i].Op switch { Op.Add => '+', Op.Remove => '-', _ => ' ' };
            builder.Append(prefix).Append(script[i].Line).Append('\n');
        }
    }

    private static List<(Op Op, string Line)> Script(IReadOnlyList<string> before, IReadOnlyList<string> after)
    {
        var prefix = 0;

        while (prefix < before.Count && prefix < after.Count && before[prefix] == after[prefix])
        {
            prefix++;
        }

        var suffix = 0;

        while (suffix < before.Count - prefix && suffix < after.Count - prefix
               && before[before.Count - 1 - suffix] == after[after.Count - 1 - suffix])
        {
            suffix++;
        }

        var a = before.Skip(prefix).Take(before.Count - prefix - suffix).ToArray();
        var b = after.Skip(prefix).Take(after.Count - prefix - suffix).ToArray();
        var script = new List<(Op, string)>();

        for (var i = 0; i < prefix; i++)
        {
            script.Add((Op.Same, before[i]));
        }

        script.AddRange(Middle(a, b));

        for (var i = before.Count - suffix; i < before.Count; i++)
        {
            script.Add((Op.Same, before[i]));
        }

        return script;
    }

    private static IEnumerable<(Op, string)> Middle(string[] a, string[] b)
    {
        if ((long)a.Length * b.Length > MaxCells)
        {
            return a.Select(l => (Op.Remove, l)).Concat(b.Select(l => (Op.Add, l)));
        }

        var lengths = new int[a.Length + 1, b.Length + 1];

        for (var i = a.Length - 1; i >= 0; i--)
        {
            for (var j = b.Length - 1; j >= 0; j--)
            {
                lengths[i, j] = a[i] == b[j] ? lengths[i + 1, j + 1] + 1 : Math.Max(lengths[i + 1, j], lengths[i, j + 1]);
            }
        }

        var result = new List<(Op, string)>();
        int x = 0, y = 0;

        while (x < a.Length && y < b.Length)
        {
            if (a[x] == b[y])
            {
                result.Add((Op.Same, a[x]));
                x++;
                y++;
            }
            else if (lengths[x + 1, y] >= lengths[x, y + 1])
            {
                result.Add((Op.Remove, a[x++]));
            }
            else
            {
                result.Add((Op.Add, b[y++]));
            }
        }

        while (x < a.Length)
        {
            result.Add((Op.Remove, a[x++]));
        }

        while (y < b.Length)
        {
            result.Add((Op.Add, b[y++]));
        }

        return result;
    }
}
