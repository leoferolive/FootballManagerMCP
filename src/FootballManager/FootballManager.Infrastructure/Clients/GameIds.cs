using System.Globalization;
using System.Text.Json;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Domain.Scouting;
using FootballManager.Domain.Status;
using FootballManager.Infrastructure.Constants;
using Microsoft.Extensions.Logging;

namespace FootballManager.Infrastructure.Clients;

/// <summary>What was resolved last, kept for the life of the process (a game patch needs the API restarted, or GET /compatibility).</summary>
internal sealed class ResolvedIdsCache
{
    public ResolvedIds? Value { get; set; }
}

/// <summary>The game's numbers for the ids MCPFM sends, each by name; the number the code holds where the game has no such name.</summary>
internal sealed class ResolvedIds(IReadOnlyList<IdCheck> checks)
{
    public IReadOnlyList<IdCheck> Checks { get; } = checks;

    /// <summary>A resolved number is the game's; one that couldn't be resolved is the one the code holds.</summary>
    public long ValueOf(string name, long fallback)
    {
        return Checks.FirstOrDefault(check => check.Name == name) is { State: IdState.Ok or IdState.Different, Resolved: { } resolved }
            ? resolved
            : fallback;
    }

    public uint ActionId(PlayerMenuAction action)
    {
        return (uint)ValueOf(ScoutingConstants.ActionNameOf(action), ScoutingConstants.ActionIdOf(action));
    }

    public int DoActionEvent => (int)ValueOf(ScoutingConstants.DoActionEvent, ScoutingConstants.DoActionEventId);

    /// <summary>The session card's date field, as the game takes a field without a unique name: "#id".</summary>
    public string CardDateField => $"#{ValueOf(TrainingConstants.CardDateName, TrainingConstants.CardDateId).ToString(CultureInfo.InvariantCulture)}";

    public string FocusTypeField => $"#{ValueOf(TrainingConstants.FocusTypeName, TrainingConstants.FocusTypeId).ToString(CultureInfo.InvariantCulture)}";
}

// Looks up, by name in the game, the ids the code holds as numbers (action ids, the do-action event, hashed field ids),
// and uses the game's number where it differs, with a warning: a game patch that renumbers them would otherwise make
// a change go to the wrong place without a word. The first answer is kept per process; GET /compatibility asks again.
// Where the game can't be asked (closed, or a plugin without /ids), the code's numbers are used and the report says
// they weren't checked.
internal sealed class GameIds(GameBridge bridge, ResolvedIdsCache cache, ILogger<GameIds> logger) : IGameIdsClient
{
    private const string IdsPath = "/ids?set=property&names=";

    public async Task<ResolvedIds> GetAsync(CancellationToken cancellationToken)
    {
        return cache.Value ?? (await ResolveAsync(cancellationToken)).Ids;
    }

    public async Task<IdReport?> CheckAsync(bool refresh, CancellationToken cancellationToken = default)
    {
        var (ids, reachable) = refresh || cache.Value is null
            ? await ResolveAsync(cancellationToken)
            : (cache.Value, true);

        return reachable
            ? new IdReport { Summary = IdReport.SummaryOf(ids.Checks), Checks = ids.Checks.ToList() }
            : null;
    }

    private async Task<(ResolvedIds Ids, bool Reachable)> ResolveAsync(CancellationToken cancellationToken)
    {
        var enums = await TryAsync<Dictionary<string, Dictionary<string, JsonElement>>>(
            $"/enums?types={Uri.EscapeDataString(ScoutingConstants.ActionIdEnum)},{Uri.EscapeDataString(ScoutingConstants.EventIdEnum)}",
            cancellationToken);

        var fieldNames = GameIdSpecs.All.Where(spec => spec.Kind is IdKind.FieldId or IdKind.PropertyName).Select(spec => spec.Name);
        var fields = await TryAsync<Dictionary<string, long?>>(IdsPath + Uri.EscapeDataString(string.Join(',', fieldNames)), cancellationToken);

        var checks = GameIdSpecs.All.Select(spec => Check(spec, enums, fields)).ToList();
        var resolved = new ResolvedIds(checks);

        foreach (var check in checks.Where(check => check.State is IdState.Different or IdState.NotFound))
        {
            logger.LogWarning(
                "Game id {Name} ({Kind}) is {State}: the game has {Resolved}, the code holds {Expected}. {Note}",
                check.Name, check.Kind, check.State, check.Resolved?.ToString(CultureInfo.InvariantCulture) ?? "no such name",
                check.Expected?.ToString(CultureInfo.InvariantCulture) ?? "no number", check.Note);
        }

        // Nothing answered: the game is closed, which is not what the next request should inherit.
        var reachable = enums is not null || fields is not null;

        if (enums is not null)
        {
            cache.Value = resolved;
        }

        return (resolved, reachable);
    }

    private static IdCheck Check(IdSpec spec, Dictionary<string, Dictionary<string, JsonElement>>? enums, Dictionary<string, long?>? fields)
    {
        var check = new IdCheck
        {
            Name = spec.Name,
            Kind = char.ToLowerInvariant(spec.Kind.ToString()[0]) + spec.Kind.ToString()[1..],
            Expected = spec.Expected,
            UsedByWrites = spec.UsedByWrites,
            Note = spec.Note
        };

        if (spec.Kind == IdKind.Constant)
        {
            check.State = IdState.Unverifiable;
            return check;
        }

        (bool Answered, long? Value) asked = spec.Kind switch
        {
            IdKind.ActionId => ValueIn(enums, ScoutingConstants.ActionIdEnum, spec.Name),
            IdKind.EventId or IdKind.EventName => ValueIn(enums, ScoutingConstants.EventIdEnum, spec.Name),
            _ => fields is null ? (false, null) : (true, fields.GetValueOrDefault(spec.Name))
        };

        if (!asked.Answered)
        {
            check.State = IdState.NotChecked;
            check.Note ??= spec.Kind is IdKind.FieldId or IdKind.PropertyName
                ? "The plugin didn't answer /ids (a plugin built before this check has no such endpoint: update it)."
                : "The plugin didn't answer /enums.";
            return check;
        }

        check.Resolved = asked.Value;
        check.State = asked.Value is null ? IdState.NotFound
            : spec.Expected is null || spec.Expected == asked.Value ? IdState.Ok
            : IdState.Different;

        return check;
    }

    private static (bool Answered, long? Value) ValueIn(Dictionary<string, Dictionary<string, JsonElement>>? enums, string type, string name)
    {
        if (enums is null || !enums.TryGetValue(type, out var values))
        {
            return (false, null);
        }

        return (true, values.TryGetValue(name, out var value) && value.TryGetInt64(out var number) ? number : null);
    }

    // Null when the plugin couldn't answer: not running, or without the endpoint.
    private async Task<T?> TryAsync<T>(string path, CancellationToken cancellationToken)
        where T : class
    {
        try
        {
            return await bridge.GetJsonAsync<T>(path, cancellationToken);
        }
        catch (Exception exception) when (exception is GameUnavailableException or JsonException)
        {
            logger.LogDebug(exception, "The plugin didn't answer {Path}", path.Split('?')[0]);
            return null;
        }
    }
}
