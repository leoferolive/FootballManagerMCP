using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Targets;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos;
using FootballManager.Infrastructure.Dtos.Status;
using FootballManager.Infrastructure.Targets;
using Microsoft.Extensions.Logging;

namespace FootballManager.Infrastructure.Clients;

// The HTTP side of the MCPFM plugin inside the game: queries go out, the game's values come back as JSON. The plugin is
// a generic pipe; which paths make up a player or a tactic lives in the clients using this.
internal sealed class GameBridge(
    IHttpClientFactory httpClientFactory, ILogger<GameBridge> logger, OwnTeamState ownTeamState,
    GameTargets? targets = null, RequestTarget? requestTarget = null)
{
    public const string HttpClientName = "GameBridge";

    // Whether a team read left another team as the game's current one; the process's, as the bridge lives per request.
    public OwnTeamState OwnTeamState { get; } = ownTeamState;

    // The target this request was routed to (null with the single bridge or when none was chosen).
    public string? TargetName => requestTarget?.Name;

    // The HTTP client of the target this request was routed to (the plain bridge's with one target). With several targets and none
    // chosen (none connected, two connected) the request fails with the reason.
    public string ClientName
    {
        get
        {
            if (targets is { IsMultiTarget: true } && requestTarget?.Name is null)
            {
                throw new GameUnavailableException(requestTarget?.Problem ?? "Nenhum alvo de jogo foi escolhido para este pedido.");
            }

            return targets is null ? HttpClientName : targets.ClientNameOf(requestTarget?.Name);
        }
    }

    // A request that failed to reach the game: what the probes saw of the targets may be old.
    private void ReachFailed() => targets?.Invalidate();

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <param name="healOwnTeam">
    /// False only for the read that puts the user's team back: every other read and write first makes sure it's back.
    /// </param>
    public async Task<BridgeRecordDto<TValues>> GetRecordAsync<TValues>(
        BridgeQuery query, CancellationToken cancellationToken, bool healOwnTeam = true) where TValues : new()
    {
        if (healOwnTeam)
        {
            await OwnTeam.EnsureAsync(this, cancellationToken);
        }

        // Putting the user's team back is bookkeeping, refused on its own terms: it doesn't ask the game what it is doing.
        var record = await GetAsync<BridgeRecordDto<TValues>>(query.ToString(), cancellationToken, explainBusy: healOwnTeam);
        LogUnanswered([record]);
        return record;
    }

    /// <param name="gapsExpected">
    /// Set when the game is expected to leave some values out (e.g. role ratings for players who can't play a position),
    /// so they aren't logged as problems.
    /// </param>
    public async Task<BridgeListDto<TValues>> GetListAsync<TValues>(
        BridgeQuery query, CancellationToken cancellationToken, bool gapsExpected = false) where TValues : new()
    {
        await OwnTeam.EnsureAsync(this, cancellationToken);
        var list = await GetAsync<BridgeListDto<TValues>>(query.ToString(), cancellationToken);

        if (!gapsExpected)
        {
            LogUnanswered(list.Items);
        }

        return list;
    }

    /// <summary>
    /// As <see cref="GetListAsync{TValues}"/>, read once more when the game left any row's values pending: a busy game
    /// answers some reads before it has built their values (another team's squad came back with names only).
    /// </summary>
    public async Task<BridgeListDto<TValues>> GetListAnsweredAsync<TValues>(
        BridgeQuery query, CancellationToken cancellationToken, bool gapsExpected = false) where TValues : new()
    {
        var list = await GetListAsync<TValues>(query, cancellationToken, gapsExpected);

        return Unanswered(list).Count > 0 ? await GetListAsync<TValues>(query, cancellationToken, gapsExpected) : list;
    }

    /// <summary>The paths the game left pending or rejected in any of the list's rows, in the order first met.</summary>
    public static List<string> Unanswered<TValues>(BridgeListDto<TValues> list) where TValues : new()
    {
        return list.Items.SelectMany(row => (row.Pending ?? []).Concat(row.Errors?.Keys ?? Enumerable.Empty<string>())).Distinct().ToList();
    }

    /// <summary>The user's first-team players, one record each; "contexts" passes the user's manager and team.</summary>
    public async Task<BridgeListDto<TValues>> GetSquadAsync<TValues>(IEnumerable<string> paths, CancellationToken cancellationToken)
        where TValues : new()
    {
        await OwnTeam.EnsureAsync(this, cancellationToken);
        var squad = await GetAsync<BridgeListDto<TValues>>(
            $"/squad?contexts=true&props={Uri.EscapeDataString(string.Join(',', paths))}", cancellationToken);

        LogUnanswered(squad.Items);
        return squad;
    }

    /// <summary>The game's names for ids it uses as values, e.g. a team instruction's option ("MuchHigherTempo").</summary>
    public async Task<Dictionary<string, string?>> GetNamesAsync(IEnumerable<ulong> ids, CancellationToken cancellationToken)
    {
        var list = string.Join(',', ids.Distinct());

        return list.Length == 0
            ? []
            : await GetAsync<Dictionary<string, string?>>($"/names?ids={list}", cancellationToken);
    }

    /// <summary>Logs something the caller should know about a read that has no warnings channel of its own.</summary>
    public void Warn(string message)
    {
        logger.LogWarning("{Message}", message);
    }

    // The Continue button's states in which the game works or saves: its answers to reads are then empty or late.
    private static readonly HashSet<string> BusyStates = new(StringComparer.Ordinal) { "Processing", "Saving", "NeedHumanManagerAndSaving" };

    /// <summary>
    /// For a read that failed or came back empty: a message saying the game is busy processing (so the caller asks again
    /// when it is idle), or null when it isn't, or couldn't say. A cheap read of the Continue button's state, made only on
    /// these failure paths, never on a healthy read. It never throws.
    /// </summary>
    public async Task<string?> BusyMessageAsync(CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return null;
        }

        // A read fans out over many lists (a competition per nation...), each of which may find an anomaly at the same
        // moment: they share one probe, and its answer stands for a few seconds, so one operation asks the game once.
        Task<string?> probe;

        lock (_probeLock)
        {
            if (_probe is null || Environment.TickCount64 - _probeAt > ProbeReuseMs)
            {
                _probe = ProbeAsync();
                _probeAt = Environment.TickCount64;
            }

            probe = _probe;
        }

        try
        {
            return await probe.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    private const long ProbeReuseMs = 3000;
    private readonly object _probeLock = new();
    private Task<string?>? _probe;
    private long _probeAt;

    private async Task<string?> ProbeAsync()
    {
        // The plugin gives up after GameAnswerTimeoutMs; the client waits longer, as the status read does, so the plugin's
        // own answer (not a client timeout racing it) is what comes back.
        using var timeout = new CancellationTokenSource(StatusConstants.ReadTimeoutMs);

        try
        {
            var http = httpClientFactory.CreateClient(ClientName);
            using var response = await http.GetAsync(
                $"{StatusConstants.ContinueQuery}&timeoutMs={StatusConstants.GameAnswerTimeoutMs}", timeout.Token);

            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            var record = await response.Content.ReadFromJsonAsync<BridgeRecordDto<BridgeContinueDto>>(JsonOptions, timeout.Token);

            return record?.Values.State is { } state && BusyStates.Contains(state)
                ? $"The game is busy ({state}): ask again when it is idle (the Continue button back to CanContinue)."
                : null;
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or OperationCanceledException or NotSupportedException)
        {
            logger.LogDebug(exception, "The game didn't say its Continue state after a failed read");
            return null;
        }
    }

    /// <summary>A plugin endpoint that answers text, e.g. /status.</summary>
    public async Task<string> GetTextAsync(string path, CancellationToken cancellationToken)
    {
        var http = httpClientFactory.CreateClient(ClientName);

        try
        {
            using var response = await http.GetAsync(path, cancellationToken);

            return response.IsSuccessStatusCode
                ? await response.Content.ReadAsStringAsync(cancellationToken)
                : throw new GameUnavailableException($"The game couldn't answer ({(int)response.StatusCode}) {path}.");
        }
        catch (HttpRequestException exception)
        {
            ReachFailed();
            throw new GameUnavailableException($"Football Manager isn't answering on {http.BaseAddress}.", exception);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            ReachFailed();
            throw new GameUnavailableException("The game didn't answer in time (it may be busy processing).", exception);
        }
    }

    /// <summary>A plugin endpoint whose JSON isn't a record, e.g. /enums or /instructions.</summary>
    public Task<T> GetJsonAsync<T>(string path, CancellationToken cancellationToken, string? notFoundMessage = null, bool rejectionThrows = false)
    {
        return GetAsync<T>(path, cancellationToken, rejectionThrows: rejectionThrows, notFoundMessage: notFoundMessage);
    }

    /// <summary>
    /// A write (see BridgeQuery.ToWrite). The game refusing it, e.g. a player already in the position, throws
    /// <see cref="GameRejectedException"/> with its reason.
    /// </summary>
    public async Task<T> WriteAsync<T>(string path, CancellationToken cancellationToken, string? notFoundMessage = null)
    {
        await OwnTeam.EnsureAsync(this, cancellationToken);
        return await GetAsync<T>(
            await StampedAsync(path, cancellationToken), cancellationToken, rejectionThrows: true, write: true, notFoundMessage: notFoundMessage);
    }

    /// <summary>
    /// A write that is one of many in a request on purpose, and moves the game's date itself (the Continue button): it
    /// isn't stamped with the date the request began on, which the next click would find changed; the caller puts in
    /// the path the date each click was decided on (expectDate). The plugin's own guard still checks the game before each one.
    /// </summary>
    public async Task<T> WriteMovingDateAsync<T>(string path, CancellationToken cancellationToken, string? notFoundMessage = null)
    {
        await OwnTeam.EnsureAsync(this, cancellationToken);
        return await GetAsync<T>(path, cancellationToken, rejectionThrows: true, write: true, notFoundMessage: notFoundMessage);
    }

    // The game's date when this request's first write began (the bridge lives per request, so that's the operation).
    private string? _writeDate;

    // A change that takes many writes (a tactic edit) must stop if the user presses Continue meanwhile. So the first
    // write asks the plugin's /write-check first (refusing at once if changes aren't allowed, with the plugin's own
    // reason, and taking the date), and every write of the request carries expectDate=<that date>: the plugin refuses
    // it once the game's date differs. A dry run writes nothing, so it is neither checked nor stamped.
    private async Task<string> StampedAsync(string path, CancellationToken cancellationToken)
    {
        // Defensive only: the services never send dryRun to the plugin (a dry run is planned from reads), so this
        // branch isn't reached today; it keeps a future dry-run write from being checked or stamped.
        if (path.Contains("dryRun=true", StringComparison.Ordinal))
        {
            return path;
        }

        if (_writeDate is null)
        {
            var check = await GetAsync<BridgeWriteCheckDto>(
                $"{StatusConstants.WriteCheckEndpoint}?timeoutMs={StatusConstants.WriteCheckTimeoutMs}", cancellationToken,
                notFoundMessage: StatusConstants.PluginPredatesWriteCheck);

            if (check.Allowed is not true)
            {
                throw new GameRejectedException(check.Reason ?? "The plugin didn't say whether changes are allowed; nothing was written.");
            }

            _writeDate = check.Date
                ?? throw new GameRejectedException("The game didn't say today's date, so a change can't be tracked; nothing was written.");
        }

        return $"{path}{(path.Contains('?') ? '&' : '?')}expectDate={Uri.EscapeDataString(_writeDate)}";
    }

    // Writes go as POST with a header of the plugin's own: a web page can't send that header to localhost without a
    // CORS check the plugin never answers, so a page open in a browser can't change the game (plugin 0.13.0 refuses
    // writes sent any other way).
    private const string WriteHeader = "X-MCPFM-Write";

    private async Task<T> GetAsync<T>(string path, CancellationToken cancellationToken, bool rejectionThrows = false, bool write = false,
        string? notFoundMessage = null, bool explainBusy = true)
    {
        var http = httpClientFactory.CreateClient(ClientName);
        HttpResponseMessage response;

        try
        {
            if (write)
            {
                // An empty body still states its length: HTTP.sys refuses a POST without one (411).
                using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new ByteArrayContent([]) };
                request.Headers.Add(WriteHeader, "true");
                response = await http.SendAsync(request, cancellationToken);
            }
            else
            {
                response = await http.GetAsync(path, cancellationToken);
            }
        }
        catch (HttpRequestException exception)
        {
            ReachFailed();
            throw new GameUnavailableException(
                $"Football Manager isn't answering on {http.BaseAddress}: is the game running, with the MCPFM plugin installed?",
                exception);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new GameUnavailableException(
                (write || !explainBusy ? null : await BusyMessageAsync(cancellationToken)) ?? "The game didn't answer in time (it may be busy processing).", exception);
        }

        if (!response.IsSuccessStatusCode)
        {
            // The plugin answers errors in plain text, its first line being the reason (e.g. no save loaded yet).
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            var reason = body.Split('\n')[0].Trim();

            // An endpoint this plugin doesn't have: the caller says what that means (an old plugin).
            if (notFoundMessage is not null && response.StatusCode == HttpStatusCode.NotFound)
            {
                throw new GameRejectedException(notFoundMessage);
            }

            if (rejectionThrows && response.StatusCode == HttpStatusCode.BadRequest)
            {
                throw new GameRejectedException(reason);
            }

            // A read the game answered with 400 is the plugin refusing the query (an ArgumentException). Only its own fixed English
            // texts for a selector that matches nothing say "the game doesn't have it" (422); any other 400 is a query the game
            // doesn't understand (an MCPFM bug or a game version it doesn't know), and "No root binding named" is ambiguous (a root
            // that isn't open, or one a patch renamed), so it is told as not understood too. Writes never reach here (they throw
            // GameRejectedException above), and the pre-write check keeps its answer as a failed read.
            if (!write && response.StatusCode == HttpStatusCode.BadRequest
                && !path.StartsWith(StatusConstants.WriteCheckEndpoint, StringComparison.Ordinal))
            {
                var selector = SelectorOf(path);

                if (IsMissingItem(reason))
                {
                    var busyNote = explainBusy ? await BusyMessageAsync(cancellationToken) : null;

                    // An empty list or an unlisted id may be transient while the game processes.
                    throw new GameItemNotFoundException(
                        $"The game doesn't have what was asked for at {selector}: {reason}{(busyNote is null ? "" : $" {busyNote}")}", selector);
                }

                throw new GameQueryNotUnderstoodException(
                    $"MCPFM asked something the game doesn't understand at {selector} (an MCPFM bug, or a game version it doesn't know): {reason}", selector);
            }

            // A read the game failed (e.g. a list it didn't send in time) while it processes: say so, not a bare server error.
            var busy = !write && explainBusy && (int)response.StatusCode >= 500 ? await BusyMessageAsync(cancellationToken) : null;

            if (busy is not null)
            {
                logger.LogWarning("The game answered {Status} to {Path} while busy: {Reason}", (int)response.StatusCode, path.Split('?')[0], reason);
                var nothingWritten = path.StartsWith(StatusConstants.WriteCheckEndpoint, StringComparison.Ordinal) ? " Nothing was written." : "";

                throw new GameUnavailableException($"{busy}{nothingWritten} (the game said: {reason})");
            }

            throw new GameUnavailableException($"The game couldn't answer ({(int)response.StatusCode}): {reason}");
        }

        try
        {
            return await response.Content.ReadFromJsonAsync<T>(JsonOptions, cancellationToken)
                ?? throw new GameUnavailableException("The game sent an empty answer.");
        }
        catch (JsonException exception)
        {
            // A 200 whose body isn't the JSON asked for (a game that answers half-built).
            throw new GameUnavailableException($"The game couldn't answer: its answer wasn't readable ({exception.Message})", exception);
        }
    }

    // The plugin's own fixed texts for a selector that matches nothing: RecordPaths.cs ("No item of '...' has", "'...' is empty:
    // nothing has ...", "'...' has N items; [i] must be 0 to N-1.") and DataQueries.cs ("'...' has N items; index must be 0 to N-1.").
    // Never the game's own texts.
    private static bool IsMissingItem(string reason) =>
        reason.StartsWith("No item of '", StringComparison.Ordinal)
        || reason.Contains("' is empty: nothing has ", StringComparison.Ordinal)
        || (reason.Contains(" items; ", StringComparison.Ordinal) && reason.Contains(" must be 0 to ", StringComparison.Ordinal));

    // What the request pointed at: its base selector (the record), else its list, else its root, else the endpoint.
    private static string SelectorOf(string path)
    {
        var at = path.IndexOf('?', StringComparison.Ordinal);
        var query = at < 0 ? "" : path[(at + 1)..];

        var pairs = query.Split('&', StringSplitOptions.RemoveEmptyEntries);

        foreach (var key in new[] { "base=", "list=", "root=" })
        {
            var pair = pairs.FirstOrDefault(p => p.StartsWith(key, StringComparison.Ordinal));

            if (pair is not null)
            {
                return Uri.UnescapeDataString(pair[key.Length..]);
            }
        }

        return at < 0 ? path : path[..at];
    }

    private void LogUnanswered<TValues>(IReadOnlyCollection<BridgeRecordDto<TValues>> records) where TValues : new()
    {
        var pending = records.SelectMany(r => r.Pending ?? []).Distinct().ToList();
        var errors = records.SelectMany(r => r.Errors ?? []).Select(e => $"{e.Key}: {e.Value}").Distinct().ToList();

        if (pending.Count > 0)
        {
            logger.LogWarning("The game didn't answer {Paths} for some records", pending);
        }

        if (errors.Count > 0)
        {
            logger.LogWarning("The game rejected {Errors}", errors);
        }
    }
}
