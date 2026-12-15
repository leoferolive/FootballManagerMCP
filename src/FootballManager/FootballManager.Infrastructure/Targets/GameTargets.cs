using System.Net.Http.Json;
using System.Text.Json;
using FootballManager.Application.Targets;
using FootballManager.Domain.Targets;
using FootballManager.Infrastructure.Clients;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos.Status;
using FootballManager.Infrastructure.Settings;
using Microsoft.Extensions.Logging;

namespace FootballManager.Infrastructure.Targets;

/// <summary>
/// The games the API can reach and the rule that only one is connected at a time. A target is connected when its plugin answers
/// and a save is loaded; exactly one connected is the active one. The probes are short and run in parallel, and their result is
/// kept for a few seconds (and dropped when a request to the game fails).
/// </summary>
internal sealed class GameTargets : IGameTargets
{
    public static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(4);

    // A target that was connected and then doesn't answer in time may just be busy (a Continue keeps the game's main thread):
    // it still counts as connected for a while, so the other game isn't taken for the only one meanwhile. A refused connection
    // (the game closed) counts at once.
    public static readonly TimeSpan BusyGrace = TimeSpan.FromSeconds(60);

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly TimeProvider _time;
    private readonly ILogger<GameTargets> _logger;
    private readonly IReadOnlyList<Target> _targets;
    private readonly Dictionary<string, OwnTeamState> _ownTeams;
    private readonly Dictionary<string, GameTarget> _lastConnected = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTimeOffset> _lastConnectedAt = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _inFlight = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _probing = new(1, 1);
    private TargetsOverview? _cached;
    private DateTimeOffset _cachedUntil;
    private long _generation;

    public GameTargets(
        InfrastructureSettings settings, IHttpClientFactory httpClientFactory, OwnTeamState firstOwnTeam, TimeProvider time, ILogger<GameTargets> logger)
    {
        _httpClientFactory = httpClientFactory;
        _time = time;
        _logger = logger;

        IsMultiTarget = settings.Targets.Count > 0;
        var probeTimeout = TimeSpan.FromMilliseconds(Math.Max(100, settings.ProbeTimeoutMs));
        _targets = IsMultiTarget
            ? settings.Targets.Select(target => new Target(
                target.Name.Trim(), ClientNamePrefix + target.Name.Trim(),
                target.ProbeTimeoutMs is { } own ? TimeSpan.FromMilliseconds(Math.Max(100, own)) : probeTimeout)).ToList()
            : [new Target(InfrastructureSettings.DefaultTargetName, GameBridge.HttpClientName, probeTimeout)];

        if (_targets.Select(target => target.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != _targets.Count
            || _targets.Any(target => target.Name.Length == 0))
        {
            throw new InvalidOperationException("InfrastructureSettings:Targets needs a distinct, non-empty Name for each target.");
        }

        // The user's-team state lives per target: one game's lost team must not leak into the other's. The first reuses the
        // singleton the bridge always had, so with a single target nothing changes.
        _ownTeams = new Dictionary<string, OwnTeamState>(StringComparer.OrdinalIgnoreCase);

        foreach (var (target, index) in _targets.Select((target, index) => (target, index)))
        {
            _ownTeams[target.Name] = index == 0 ? firstOwnTeam : new OwnTeamState();
        }
    }

    public const string ClientNamePrefix = GameBridge.HttpClientName + ":";

    public bool IsMultiTarget { get; }

    public IReadOnlyList<string> Names => _targets.Select(target => target.Name).ToList();

    /// <summary>The HTTP client's name for a target (the plain bridge's when there's one unnamed target).</summary>
    public string ClientNameOf(string? name)
    {
        return _targets.FirstOrDefault(target => string.Equals(target.Name, name, StringComparison.OrdinalIgnoreCase))?.ClientName
               ?? GameBridge.HttpClientName;
    }

    public OwnTeamState OwnTeamOf(string? name)
    {
        return name is not null && _ownTeams.TryGetValue(name, out var state) ? state : _ownTeams[_targets[0].Name];
    }

    public string? Canonical(string name)
    {
        return _targets.FirstOrDefault(target => string.Equals(target.Name, name, StringComparison.OrdinalIgnoreCase))?.Name;
    }

    /// <summary>
    /// Marks a request of the API's own as running on the target until disposed: while it runs, a probe the game doesn't answer in
    /// time is the game busy with that request (a get_tactics on the Deck takes over a minute), never the game gone.
    /// </summary>
    public IDisposable BeginRequest(string name)
    {
        lock (_lastConnected)
        {
            _inFlight[name] = _inFlight.GetValueOrDefault(name) + 1;
        }

        return new InFlight(this, name);
    }

    private void EndRequest(string name)
    {
        lock (_lastConnected)
        {
            if (_inFlight.TryGetValue(name, out var count) && count > 1)
            {
                _inFlight[name] = count - 1;
            }
            else
            {
                _inFlight.Remove(name);
            }
        }
    }

    public void Invalidate()
    {
        Interlocked.Increment(ref _generation);
        _cachedUntil = DateTimeOffset.MinValue;
    }

    public async Task<TargetsOverview> GetAsync(CancellationToken cancellationToken = default)
    {
        if (_cached is { } cached && _time.GetUtcNow() < _cachedUntil)
        {
            return cached;
        }

        await _probing.WaitAsync(cancellationToken);

        try
        {
            // Another request probed while this one waited.
            if (_cached is { } fresh && _time.GetUtcNow() < _cachedUntil)
            {
                return fresh;
            }

            var generation = Interlocked.Read(ref _generation);
            var probes = await Task.WhenAll(_targets.Select(target => ProbeAsync(target, cancellationToken)));
            var overview = Decide(probes);

            _cached = overview;

            // A failure reported meanwhile means what was just seen is already old.
            _cachedUntil = generation == Interlocked.Read(ref _generation) ? _time.GetUtcNow() + CacheFor : DateTimeOffset.MinValue;
            return overview;
        }
        finally
        {
            _probing.Release();
        }
    }

    public async Task<TargetSelection> SelectAsync(string? requested, bool write, CancellationToken cancellationToken = default)
    {
        var overview = await GetAsync(cancellationToken);
        var tried = string.Join(", ", _targets.Select(target => target.Name));

        if (requested is not null)
        {
            var name = Canonical(requested);

            if (name is null)
            {
                return new TargetSelection(null, $"Alvo desconhecido '{requested}': use um destes: {tried}.");
            }

            if (write && overview.Active != name)
            {
                return new TargetSelection(null, overview.Active is null
                    ? NotAvailable(overview, tried)
                    : $"Escritas vao sempre para o unico jogo conectado ({overview.Active}); o alvo '{name}' nao pode ser escolhido.");
            }

            return new TargetSelection(name);
        }

        if (overview.Conflict)
        {
            return new TargetSelection(null, write
                ? $"{overview.Warning} Nada foi escrito."
                : $"{overview.Warning} Leituras exigem um alvo explicito: envie o cabecalho X-MCPFM-Target (ou ?target=) com um de: {tried}.");
        }

        return overview.Active is { } active ? new TargetSelection(active) : new TargetSelection(null, NotAvailable(overview, tried));
    }

    private static string NotAvailable(TargetsOverview overview, string tried)
    {
        var states = string.Join("; ", overview.Targets.Select(target =>
            $"{target.Name}: {(target.Busy ? "nao respondeu a tempo (ocupado?)" : target.Reachable ? "jogo aberto, sem save carregado" : "sem resposta")}"));

        return $"Nenhum jogo conectado (alvos tentados: {tried} -> {states}). Abra o jogo, com o plugin MCPFM, e carregue um save em um deles.";
    }

    private TargetsOverview Decide(GameTarget[] probes)
    {
        var connected = probes.Where(probe => probe.Connected).ToList();
        var conflict = connected.Count > 1;
        var active = connected.Count == 1 ? connected[0].Name : null;

        foreach (var probe in probes)
        {
            probe.Active = probe.Name == active;
            probe.Conflict = conflict && probe.Connected;
        }

        var sameSave = conflict
                       && connected.All(probe => !string.IsNullOrEmpty(probe.SaveName))
                       && connected.Select(probe => probe.SaveName).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1;

        string? warning = null;

        if (conflict)
        {
            var list = string.Join(" e ", connected.Select(probe => $"{probe.Name} (save {probe.SaveName ?? "?"})"));
            warning = $"Dois jogos conectados: {list} - feche um.";

            if (sameSave)
            {
                warning += $" ATENCAO: os dois abriram o MESMO save ('{connected[0].SaveName}'): o Syncthing vai gerar conflito entre as copias " +
                           "e um dos lados perde o progresso. Feche um dos jogos antes de qualquer outra coisa e nao grave nada.";
            }
        }

        return new TargetsOverview { Targets = [.. probes], Active = active, Conflict = conflict, SameSave = sameSave, Warning = warning };
    }

    // What the plugin says of the game: /status for the plugin and the version, /session for the save, the same reads the
    // status makes. Both share one short deadline.
    private async Task<GameTarget> ProbeAsync(Target target, CancellationToken cancellationToken)
    {
        var result = new GameTarget { Name = target.Name };
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(target.ProbeTimeout);
        var timedOut = false;

        try
        {
            var http = _httpClientFactory.CreateClient(target.ClientName);
            var status = http.GetAsync(StatusConstants.StatusEndpoint + StatusText.Query, timeout.Token);
            var session = http.GetAsync(StatusConstants.SessionEndpoint, timeout.Token);

            using var statusResponse = await status;
            using var sessionResponse = await session;

            if (statusResponse.IsSuccessStatusCode)
            {
                result.Reachable = true;
                result.GameVersion = StatusText.Parse(await statusResponse.Content.ReadAsStringAsync(timeout.Token)).Game.Version;
            }

            if (sessionResponse.IsSuccessStatusCode
                && await sessionResponse.Content.ReadFromJsonAsync<BridgeSessionDto>(JsonOptions, timeout.Token) is { } save)
            {
                result.Reachable = true;
                result.SaveLoaded = save is { Loaded: true, Loading: false };
                result.SaveName = result.SaveLoaded ? save.LoadedSave : null;
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            timedOut = true;
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException)
        {
            _logger.LogDebug(exception, "The target {Target} didn't answer.", target.Name);
        }

        result.Connected = result is { Reachable: true, SaveLoaded: true };
        return Remember(result, timedOut);
    }

    private GameTarget Remember(GameTarget probe, bool timedOut)
    {
        lock (_lastConnected)
        {
            if (probe.Connected)
            {
                _lastConnected[probe.Name] = probe;
                _lastConnectedAt[probe.Name] = _time.GetUtcNow();
                return probe;
            }

            probe.Busy = timedOut;

            // Busy with a request of the API's own: still connected however long it takes. Otherwise only for the grace period.
            if (timedOut
                && _lastConnected.TryGetValue(probe.Name, out var before)
                && (_inFlight.ContainsKey(probe.Name) || _time.GetUtcNow() - _lastConnectedAt[probe.Name] < BusyGrace))
            {
                return new GameTarget
                {
                    Name = before.Name,
                    Reachable = true,
                    SaveLoaded = true,
                    SaveName = before.SaveName,
                    GameVersion = before.GameVersion,
                    Connected = true,
                    Busy = true
                };
            }

            _lastConnected.Remove(probe.Name);
            return probe;
        }
    }

    private sealed record Target(string Name, string ClientName, TimeSpan ProbeTimeout);

    private sealed class InFlight(GameTargets owner, string name) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                owner.EndRequest(name);
            }
        }
    }
}
