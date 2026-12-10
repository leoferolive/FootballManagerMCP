using FluentResults;
using FootballManager.Application.ResultErrors;
using FootballManager.Domain.FunctionScores;
using FootballManager.Domain.Players;
using FootballManager.Domain.Scouting;

namespace FootballManager.Application.Services;

/// <summary>What a list tool must read to write its players in the format and columns asked for, and how to write them.</summary>
public sealed class ScoutedTablePlan
{
    internal ScoutedTablePlan(OutputFormat format, List<PlayerColumn> columns)
    {
        Format = format;
        Columns = columns;
        StatGroups = columns.SelectMany(c => c.Groups).Distinct().Select(g => g.ToString()).ToList();

        // Minutes, appearances and rating come with any stat group (the game gives usage with each), so a table of only those still reads one.
        if (StatGroups.Count == 0 && columns.Any(c => c.NeedsUsage))
        {
            StatGroups = [nameof(PlayerStatGroup.Discipline)];
        }

        IncludeAttributes = columns.Any(c => c.NeedsAttributes);
    }

    public OutputFormat Format { get; }

    internal List<PlayerColumn> Columns { get; }

    /// <summary>The stat groups the columns need, to read besides the ones the caller asked for.</summary>
    public IReadOnlyList<string> StatGroups { get; }

    /// <summary>True when a column is an attribute.</summary>
    public bool IncludeAttributes { get; }

    /// <summary>The list's players as a table of the columns; columns that need the player's whole team (relativeDefensiveActions, the action shares) are refused.</summary>
    public PlayerTable Build(ScoutedPlayerList list)
    {
        var none = new PeerPool("scouting", null, 0, [], [], [], []);
        return PlayerColumns.Build(Columns, list.Players.Select(p => new PlayerRowContext(ScorePlayer.From(p), none, null)));
    }
}

/// <summary>The format and columns of get_scouted_players.</summary>
public static class ScoutedPlayerTables
{
    /// <summary>The default columns of a table: who he is, where he plays and what the scouts think.</summary>
    public static IReadOnlyList<string> DefaultColumns { get; } = ["id", "name", "age", "club", "positions", "grade", "wage", "value"];

    /// <summary>Null for format json (the list as it is).</summary>
    public static Result<ScoutedTablePlan?> Plan(string? format, IReadOnlyList<string>? columns)
    {
        var parsed = OutputFormats.Parse(format);

        if (parsed.IsFailed)
        {
            return parsed.ToResult<ScoutedTablePlan?>();
        }

        if (parsed.Value == OutputFormat.Json)
        {
            return columns is { Count: > 0 }
                ? Result.Fail<ScoutedTablePlan?>(new ValidationError("columns", ["columns goes with format table or csv."]))
                : Result.Ok<ScoutedTablePlan?>(null);
        }

        var resolved = PlayerColumns.Resolve(columns is { Count: > 0 } ? columns : DefaultColumns, withScores: false, teamContext: false);

        return resolved.IsFailed
            ? resolved.ToResult<ScoutedTablePlan?>()
            : Result.Ok<ScoutedTablePlan?>(new ScoutedTablePlan(parsed.Value, resolved.Value));
    }
}
