using System.Globalization;
using System.Text.Json;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Domain.Scouting;
using FootballManager.Domain.Status;
using FootballManager.Infrastructure.Constants;
using Microsoft.Extensions.Logging;

namespace FootballManager.Infrastructure.Clients;

/// <summary>What was resolved last, kept for the life of the process.</summary>
internal sealed class ResolvedIdsCache
{
    public ResolvedIds? Value { get; set; }
}

/// <summary>The game's numbers for the ids MCPFM sends, each by name; the number the code holds where the game has no such name.</summary>
/// <param name="version">The plugin's and the game's versions it was resolved on: another one makes it stale.</param>
/// <param name="complete">Both the enums and the field ids were answered; otherwise it's kept only for a while.</param>
internal sealed class ResolvedIds(IReadOnlyList<IdCheck> checks, string version, bool complete, DateTimeOffset at)
{
    public IReadOnlyList<IdCheck> Checks { get; } = checks;
    public string Version { get; } = version;
    public bool Complete { get; } = complete;
    public DateTimeOffset At { get; } = at;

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

    /// <summary>
    /// Refuses a change whose ids the game, answering, has no name for: the number the code holds can't be trusted.
    /// An id the game numbers differently is used as the game has it, and one that couldn't be checked as the code
    /// has it, as before.
    /// </summary>
    public void EnsureWritable(WriteFeature feature)
    {
        var missing = GameIdSpecs.All
            .Where(spec => spec.Feature == feature)
            .Select(spec => Checks.FirstOrDefault(check => check.Name == spec.Name))
            .OfType<IdCheck>()
            .FirstOrDefault(check => check.State == IdState.NotFound);

        if (missing is not null)
        {
            throw new GameIncompatibleException(
                $"The game has no \"{missing.Name}\" ({missing.Note ?? "no such name"}), which this change depends on, so what it would "
                + "send can't be trusted (a game update may have renamed it). Run GET /api/v1/compatibility and update MCPFM.");
        }
    }
}

// Looks up, by name in the game, the ids the code holds as numbers (action ids, the do-action event, hashed field ids),
// and uses the game's number where it differs, with a warning: a game patch that renumbers them would otherwise make
// a change go to the wrong place without a word. What's resolved is kept per process, for the plugin's and the game's
// versions it was resolved on (read from /status on each request, which is cheap): another version, or a game that
// stopped answering, drops it. An answer missing one of its two parts (a plugin without /ids) is kept only for
// PartialRetry. GET /compatibility always asks again. Where the game can't be asked, the code's numbers are used and the
// report says they weren't checked.
internal sealed class GameIds(GameBridge bridge, ResolvedIdsCache cache, ILogger<GameIds> logger, TimeProvider time) : IGameIdsClient
{
    private const string IdsPath = "/ids?set=property&names=";

    /// <summary>How long a resolution that missed a part is used before asking again.</summary>
    public static readonly TimeSpan PartialRetry = TimeSpan.FromMinutes(5);

    // What the status and the report give the game to answer; tests shorten them.
    internal int StatusTimeoutMs { get; set; } = StatusConstants.ReadTimeoutMs;
    internal int ReportTimeoutMs { get; set; } = StatusConstants.CompatibilityTimeoutMs;

    // The request's resolution, so a change that asks several times asks the game once.
    private Task<(ResolvedIds Ids, bool Reachable)>? _resolution;

    public async Task<ResolvedIds> GetAsync(CancellationToken cancellationToken)
    {
        return (await (_resolution ??= ResolveAsync(cancellationToken, cancellationToken, force: false))).Ids;
    }

    /// <summary>The ids for a change: refused (see <see cref="ResolvedIds.EnsureWritable"/>) if the game lacks a name it needs.</summary>
    public async Task<ResolvedIds> GetForWriteAsync(WriteFeature feature, CancellationToken cancellationToken)
    {
        var ids = await GetAsync(cancellationToken);
        ids.EnsureWritable(feature);

        return ids;
    }

    // The status asks within the time it gives every read; the report may take longer. Either way a game that doesn't
    // answer in time leaves the ids out instead of holding the caller up for the bridge's full timeout.
    public async Task<IdReport?> CheckAsync(bool refresh, CancellationToken cancellationToken = default)
    {
        using var bounded = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        bounded.CancelAfter(refresh ? ReportTimeoutMs : StatusTimeoutMs);

        var resolution = refresh
            ? ResolveAsync(cancellationToken, bounded.Token, force: true)
            : _resolution ??= ResolveAsync(cancellationToken, bounded.Token, force: false);
        var (ids, reachable) = await resolution;

        if (refresh)
        {
            _resolution = resolution;
        }

        return reachable
            ? new IdReport { Summary = IdReport.SummaryOf(ids.Checks), Checks = ids.Checks.ToList() }
            : null;
    }

    private async Task<(ResolvedIds Ids, bool Reachable)> ResolveAsync(CancellationToken caller, CancellationToken bounded, bool force)
    {
        var status = await TryAsync(token => bridge.GetTextAsync(StatusConstants.StatusEndpoint + StatusText.Query, token), caller, bounded);

        if (status is null)
        {
            // Closed, or not answering: what was resolved says nothing about the game that comes up next.
            cache.Value = null;
            return (Build(null, null, string.Empty, time.GetUtcNow()), false);
        }

        var (plugin, game) = StatusText.Parse(status);
        var version = $"{plugin.Version}|{game.Version}";

        if (!force && cache.Value is { } kept && kept.Version == version
            && (kept.Complete || time.GetUtcNow() - kept.At < PartialRetry))
        {
            return (kept, true);
        }

        var enumsTask = TryAsync(
            token => bridge.GetJsonAsync<Dictionary<string, Dictionary<string, JsonElement>>>(
                $"/enums?types={Uri.EscapeDataString(ScoutingConstants.ActionIdEnum)},{Uri.EscapeDataString(ScoutingConstants.EventIdEnum)}", token),
            caller, bounded);

        var fieldNames = GameIdSpecs.All.Where(spec => spec.Kind is IdKind.FieldId or IdKind.PropertyName).Select(spec => spec.Name);
        var fieldsTask = TryAsync(
            token => bridge.GetJsonAsync<FieldIdsAnswer>(IdsPath + Uri.EscapeDataString(string.Join(',', fieldNames)), token), caller, bounded);

        await Task.WhenAll(enumsTask, fieldsTask);
        var (enums, fields) = (await enumsTask, await fieldsTask);

        var resolved = Build(enums, fields, version, time.GetUtcNow());

        foreach (var check in resolved.Checks.Where(check => check.State is IdState.Different or IdState.NotFound))
        {
            logger.LogWarning(
                "Game id {Name} ({Kind}) is {State}: the game has {Resolved}, the code holds {Expected}. {Note}",
                check.Name, check.Kind, check.State, check.Resolved?.ToString(CultureInfo.InvariantCulture) ?? "no such name",
                check.Expected?.ToString(CultureInfo.InvariantCulture) ?? "no number", check.Note);
        }

        if (enums is null && fields is null)
        {
            cache.Value = null;
            return (resolved, false);
        }

        cache.Value = resolved;
        return (resolved, true);
    }

    private static ResolvedIds Build(
        Dictionary<string, Dictionary<string, JsonElement>>? enums, FieldIdsAnswer? fields, string version, DateTimeOffset at)
    {
        var checks = GameIdSpecs.All.Select(spec => Check(spec, enums, fields)).ToList();

        return new ResolvedIds(checks, version, complete: enums is not null && fields is not null, at);
    }

    private static IdCheck Check(IdSpec spec, Dictionary<string, Dictionary<string, JsonElement>>? enums, FieldIdsAnswer? fields)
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

        var enumType = spec.Kind == IdKind.ActionId ? ScoutingConstants.ActionIdEnum : ScoutingConstants.EventIdEnum;
        var isField = spec.Kind is IdKind.FieldId or IdKind.PropertyName;

        (bool Answered, long? Value) asked = isField
            ? fields is null ? (false, null) : (true, fields.Ids.GetValueOrDefault(spec.Name))
            : ValueIn(enums, enumType, spec.Name);

        if (!asked.Answered)
        {
            check.State = IdState.NotChecked;
            check.Note ??= isField
                ? "The plugin didn't answer /ids (a plugin built before this check has no such endpoint: update it)."
                : "The plugin didn't answer /enums.";
            return check;
        }

        check.Resolved = asked.Value;
        check.State = asked.Value is null ? IdState.NotFound
            : spec.Expected is null || spec.Expected == asked.Value ? IdState.Ok
            : IdState.Different;

        if (check.State == IdState.NotFound)
        {
            check.Note = isField
                ? fields!.Ambiguous.Contains(spec.Name)
                    ? "Two ids in the property set go by this name, so which one is meant can't be told."
                    : "The property set has no such name."
                : $"{enumType} has no such name.";
        }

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

    // Null when the plugin couldn't answer: not running, without the endpoint, or not in time. Only the caller's own
    // cancellation passes through.
    private async Task<T?> TryAsync<T>(Func<CancellationToken, Task<T>> ask, CancellationToken caller, CancellationToken bounded)
        where T : class
    {
        try
        {
            return await ask(bounded);
        }
        catch (Exception exception) when (exception is GameUnavailableException or JsonException
                                          || exception is OperationCanceledException && !caller.IsCancellationRequested)
        {
            logger.LogDebug(exception, "The plugin didn't answer a request for the ids");
            return null;
        }
    }

    /// <summary>The plugin's /ids: each name's id (null if the set lacks it or two ids share it), and the names two ids share.</summary>
    private sealed class FieldIdsAnswer
    {
        public Dictionary<string, long?> Ids { get; set; } = [];
        public List<string> Ambiguous { get; set; } = [];
    }
}
