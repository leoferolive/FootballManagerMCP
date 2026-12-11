using System.Globalization;
using System.Text;
using FluentResults;
using FootballManager.Application.ResultErrors;
using FootballManager.Domain.FunctionScores;
using FootballManager.Domain.Players;

namespace FootballManager.Application.Services;

/// <summary>What a column of a table is read from: the player, the pool he is in (for composites that need his team) and, for scores, his score.</summary>
internal sealed record PlayerRowContext(ScorePlayer Player, PeerPool Pool, FunctionScorePlayer? Score);

/// <param name="Groups">The stat groups a read must bring for the column.</param>
/// <param name="Numeric">For a column that is a metric (a stat, composite, sum, derived metric, attribute or the rating): its unrounded number, which a percentile is read from.</param>
/// <param name="LowerIsBetter">Whether a lower number is the better one (a percentile flips it).</param>
internal sealed record PlayerColumn(
    string Key, Func<PlayerRowContext, object?> Value, IReadOnlyCollection<PlayerStatGroup> Groups, bool NeedsAttributes = false, bool NeedsContract = false,
    bool NeedsUsage = false, Func<PlayerRowContext, double?>? Numeric = null, bool LowerIsBetter = false);

/// <summary>
/// The columns a table can have: basic fields (name, age, club, wage, ...), any stat or composite the percentile catalogue knows (so a
/// metric added there is a column with no change here), a usage number or season total, 'attr.&lt;Attribute&gt;' and, for scores, the score.
/// </summary>
internal static class PlayerColumns
{
    public const string AttributePrefix = "attr.";
    public const int MaxColumns = 40;

    private static readonly PlayerStatGroup[] AllGroups = Enum.GetValues<PlayerStatGroup>();

    private static readonly Dictionary<string, (Func<PlayerRowContext, object?> Value, bool Contract, bool Usage)> Basic = new(StringComparer.OrdinalIgnoreCase)
    {
        ["id"] = (c => c.Player.Id, false, false),
        ["name"] = (c => c.Player.Name, false, false),
        ["age"] = (c => c.Player.Age, false, false),
        ["club"] = (c => c.Player.Club, false, false),
        ["nation"] = (c => c.Player.Nation, false, false),
        ["positions"] = (c => c.Player.Positions, false, false),
        ["bestPosition"] = (c => c.Player.BestPosition, false, false),
        ["bestRole"] = (c => c.Player.BestRole, false, false),
        ["grade"] = (c => c.Player.Grade, false, false),
        ["gradeLabel"] = (c => c.Player.GradeLabel, false, false),
        ["minutes"] = (c => c.Player.Minutes > 0 || c.Player.Peer.Detail is not null ? c.Player.Minutes : null, false, true),
        ["appearances"] = (c => c.Player.Peer.Detail?.Usage.Appearances, false, true),
        ["rating"] = (c => Round(c.Player.Rating), false, true),
        ["wage"] = (c => c.Player.WageText, true, false),
        ["wageRaw"] = (c => c.Player.WageRaw is { } wage ? (double)wage : null, true, false),
        ["value"] = (c => c.Player.ValueText, true, false)
    };

    private static readonly Dictionary<string, Func<PlayerRowContext, object?>> Scores = new(StringComparer.OrdinalIgnoreCase)
    {
        ["score"] = c => c.Score?.Score,
        ["rank"] = c => c.Score?.Rank,
        ["coverage"] = c => c.Score?.Coverage,
        ["estimated"] = c => c.Score?.Estimated,
        ["excluded"] = c => c.Score?.Excluded
    };

    /// <summary>The basic fields, for an answer that lists them.</summary>
    public static string Describe(bool withScores)
    {
        return string.Join(", ", Basic.Keys.Concat(withScores ? Scores.Keys : []))
               + ", valueMin / valueMax / valueMid (numbers from the value range's text, in the user's currency) and wageAmount (raw GBP per week), 'attr.<Attribute>' (e.g. attr.Passing; 1-20, the middle of a range), and any stat or composite of get_player_percentiles"
               + " or get_scouted_players' statGroups (e.g. 'pressuresCompletedPer90', 'defending.interceptionsPer90', 'minutes')";
    }

    /// <summary>Whether a name is one a column or a score already has, so a metric the caller defines can't take it.</summary>
    public static bool IsReserved(string name)
    {
        return Basic.ContainsKey(name) || Scores.ContainsKey(name) || name.Equals("rating", StringComparison.OrdinalIgnoreCase);
    }

    public static Result<List<PlayerColumn>> Resolve(
        IReadOnlyList<string> keys, bool withScores, bool teamContext = true, IReadOnlyDictionary<string, MetricSpec>? derived = null)
    {
        if (keys.Count == 0 || keys.Count > MaxColumns)
        {
            return Fail($"Give 1 to {MaxColumns} columns.");
        }

        var columns = new List<PlayerColumn>();
        var unknown = new List<string>();

        if (!teamContext && keys.SelectMany(k => k.Split('+', StringSplitOptions.TrimEntries)).Where(PercentileMetrics.NeedsTeam).Distinct().ToList() is { Count: > 0 } needTeam)
        {
            return Fail($"{string.Join(", ", needTeam)} need the player's whole team as context, which only a league, players or squad read has.");
        }

        foreach (var raw in keys)
        {
            var key = raw?.Trim() ?? string.Empty;

            if (columns.Any(c => c.Key.Equals(key, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            if (ResolveOne(key, withScores, derived) is { } column)
            {
                columns.Add(column);
            }
            else
            {
                unknown.Add(raw ?? string.Empty);
            }
        }

        return unknown.Count > 0
            ? Fail($"Unknown column(s): {string.Join(", ", unknown)}. Use any of: {Describe(withScores)}.")
            : Result.Ok(columns);
    }

    private static PlayerColumn? ResolveOne(string key, bool withScores, IReadOnlyDictionary<string, MetricSpec>? derived)
    {
        if (key.Equals("rating", StringComparison.OrdinalIgnoreCase))
        {
            return new PlayerColumn(
                "rating", c => Round(c.Player.Rating), [], NeedsUsage: true, Numeric: c => c.Player.Rating is > 0 ? c.Player.Rating : null);
        }

        if (Basic.TryGetValue(key, out var basic))
        {
            return new PlayerColumn(Canonical(Basic.Keys, key), basic.Value, [], NeedsContract: basic.Contract, NeedsUsage: basic.Usage);
        }

        // A metric the request defined (a weighted sum of catalogue metrics): its own name, as a number.
        if (derived is not null && derived.TryGetValue(key, out var defined))
        {
            return new PlayerColumn(
                defined.Key, c => Round(defined.Value(c.Player.Peer, c.Pool)), GroupsOf(defined), NeedsContract: PercentileMetrics.ReadsPrice(defined),
                Numeric: c => defined.Value(c.Player.Peer, c.Pool), LowerIsBetter: defined.LowerIsBetter);
        }

        if (withScores && Scores.TryGetValue(key, out var score))
        {
            return new PlayerColumn(Canonical(Scores.Keys, key), score, []);
        }

        if (key.StartsWith(AttributePrefix, StringComparison.OrdinalIgnoreCase))
        {
            var name = key[AttributePrefix.Length..].Trim();

            return PlayerAttributes.Visible.FirstOrDefault(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } attribute
                ? new PlayerColumn(
                    AttributePrefix + attribute.Name, c => Round(c.Player.Attribute(attribute.Name)?.Value), [], NeedsAttributes: true,
                    Numeric: c => c.Player.Attribute(attribute.Name)?.Value)
                : null;
        }

        // A sum of metrics ("interceptionsPer90+blocksPer90"): the total, empty when he lacks any part.
        if (key.Contains('+', StringComparison.Ordinal))
        {
            var parts = key.Split('+', StringSplitOptions.TrimEntries)
                .Select(part => derived is not null && derived.TryGetValue(part, out var defined) ? defined : PercentileMetrics.Resolve(part)).ToList();

            return parts.Count > 1 && parts.All(p => p is not null)
                ? new PlayerColumn(
                    string.Join('+', parts.Select(p => p!.Key)),
                    c => Sum(parts!, c),
                    parts.SelectMany(p => GroupsOf(p!)).Distinct().ToList(),
                    NeedsContract: parts.Any(p => PercentileMetrics.ReadsPrice(p!)),
                    Numeric: c => Total(parts!, c),
                    LowerIsBetter: parts.All(p => p!.LowerIsBetter))
                : null;
        }

        if (PercentileMetrics.Resolve(key) is { } metric)
        {
            return new PlayerColumn(
                metric.Key, c => Round(metric.Value(c.Player.Peer, c.Pool)), GroupsOf(metric), NeedsContract: PercentileMetrics.ReadsPrice(metric),
                Numeric: c => metric.Value(c.Player.Peer, c.Pool), LowerIsBetter: metric.LowerIsBetter);
        }

        // A usage number or a season total: no per-90 rule, but a fine thing to read in a table.
        if (PlayerStatKeys.Resolve(key) is { } stat)
        {
            return new PlayerColumn(
                key, c => Round(stat.ValueOf(c.Player.Peer.Detail)), stat.Group is { } group ? [group] : [], NeedsUsage: true);
        }

        return null;
    }

    private static double? Sum(List<MetricSpec?> parts, PlayerRowContext c)
    {
        return Round(Total(parts, c));
    }

    private static double? Total(List<MetricSpec?> parts, PlayerRowContext c)
    {
        double total = 0;

        foreach (var part in parts)
        {
            if (part!.Value(c.Player.Peer, c.Pool) is not { } value)
            {
                return null;
            }

            total += value;
        }

        return total;
    }

    /// <summary>The stat groups a metric reads: its own, or all of them for a composite (which can add up any); a derived metric's are its parts'.</summary>
    public static IReadOnlyCollection<PlayerStatGroup> GroupsOf(MetricSpec metric)
    {
        if (metric.Parts is { } parts)
        {
            return parts.SelectMany(GroupsOf).Distinct().ToList();
        }

        if (metric.Group is PercentileMetrics.PriceGroup or PercentileMetrics.RatingGroup)
        {
            return [];
        }

        return metric.Group == PercentileMetrics.CompositeGroup
            ? AllGroups
            : PlayerStatKeys.Resolve(metric.Key)?.Group is { } group ? [group] : AllGroups;
    }

    public static double? Round(double? value)
    {
        return value is { } number ? Math.Round(number, 4) : null;
    }

    private static string Canonical(IEnumerable<string> names, string key)
    {
        return names.First(n => n.Equals(key, StringComparison.OrdinalIgnoreCase));
    }

    private static Result<List<PlayerColumn>> Fail(string message)
    {
        return Result.Fail<List<PlayerColumn>>(new ValidationError("columns", [message]));
    }

    public static PlayerTable Build(IReadOnlyList<PlayerColumn> columns, IEnumerable<PlayerRowContext> rows)
    {
        return new PlayerTable
        {
            Columns = columns.Select(c => c.Key).ToList(),
            Rows = rows.Select(row => columns.Select(column => column.Value(row)).ToList()).ToList()
        };
    }
}

/// <summary>
/// A table as CSV text: the first line is the header, fields are separated by ';', numbers are written with '.' as the decimal
/// separator (never the machine's culture), true/false are lowercase, an empty value is an empty field. A field with ';', a quote or a
/// line break is wrapped in double quotes, with inner quotes doubled. Lines end with LF.
/// </summary>
public static class PlayerTableCsv
{
    public const char Separator = ';';

    public static string Write(PlayerTable table)
    {
        var text = new StringBuilder();
        text.Append(string.Join(Separator, table.Columns.Select(Field))).Append('\n');

        foreach (var row in table.Rows)
        {
            text.Append(string.Join(Separator, row.Select(Field))).Append('\n');
        }

        return text.ToString();
    }

    private static string Field(object? value)
    {
        var text = value switch
        {
            null => string.Empty,
            bool flag => flag ? "true" : "false",
            double number => number.ToString("0.####", CultureInfo.InvariantCulture),
            float number => number.ToString("0.####", CultureInfo.InvariantCulture),
            decimal number => number.ToString("0.####", CultureInfo.InvariantCulture),
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? string.Empty
        };

        return text.IndexOfAny([Separator, '"', '\n', '\r']) >= 0 ? $"\"{text.Replace("\"", "\"\"")}\"" : text;
    }
}

/// <summary>The output format and columns a list tool was asked for.</summary>
public static class OutputFormats
{
    public static Result<OutputFormat> Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return Result.Ok(OutputFormat.Json);
        }

        return text.Trim().ToLowerInvariant() switch
        {
            "json" => Result.Ok(OutputFormat.Json),
            "table" => Result.Ok(OutputFormat.Table),
            "csv" => Result.Ok(OutputFormat.Csv),
            _ => Result.Fail<OutputFormat>(new ValidationError("format", [$"'{text}' isn't a format. Use json, table or csv."]))
        };
    }
}
