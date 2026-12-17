using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FootballManager.Api.Extensions;
using FootballManager.Application.Targets;
using FootballManager.Infrastructure.Clients;
using FootballManager.Infrastructure.Settings;
using FootballManager.Infrastructure.Targets;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;

namespace FootballManager.Tests;

/// <summary>One game's plugin: closed, open without a save, or with a save; records what it was asked.</summary>
public sealed class FakePlugin : HttpMessageHandler
{
    public bool Closed { get; set; } = true;
    public string? Save { get; set; }
    public bool Hangs { get; set; }
    public TimeSpan Delay { get; set; }
    public List<(string Path, Dictionary<string, string> Headers)> Requests { get; } = [];

    public int Probes => Requests.Count(request => request.Path.StartsWith("/session", StringComparison.Ordinal));

    public bool Opened(string? save)
    {
        Closed = false;
        Save = save;
        return true;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.PathAndQuery;
        lock (Requests)
        {
            Requests.Add((path, request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value))));
        }

        if (Hangs)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }

        if (Delay > TimeSpan.Zero)
        {
            await Task.Delay(Delay, cancellationToken);
        }

        if (Closed)
        {
            throw new HttpRequestException("refused");
        }

        var body = path switch
        {
            _ when path.StartsWith("/status", StringComparison.Ordinal) =>
                "{\"bridge\":{\"name\":\"MCPFM Bridge\",\"version\":\"0.14.0\"},\"product\":{\"name\":\"Football Manager 27\",\"version\":\"27.2.0\"}}",
            _ when path.StartsWith("/session", StringComparison.Ordinal) =>
                $"{{\"loaded\":{(Save is null ? "false" : "true")},\"loadedSave\":{(Save is null ? "null" : $"\"{Save}\"")},\"loading\":false}}",
            _ => "{}"
        };

        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }
}

public class GameTargetsTests
{
    private readonly FakePlugin _pc = new();
    private readonly FakePlugin _deck = new();
    private readonly FakeTimeProvider _time = new();
    private readonly OwnTeamState _firstOwnTeam = new();

    private GameTargets Create(bool multi = true, Action<InfrastructureSettings>? configure = null)
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient("GameBridge:pc").Returns(_ => new HttpClient(_pc, false) { BaseAddress = new Uri("http://pc:5121") });
        factory.CreateClient("GameBridge:deck").Returns(_ => new HttpClient(_deck, false) { BaseAddress = new Uri("http://deck:5121") });
        factory.CreateClient("GameBridge").Returns(_ => new HttpClient(_pc, false) { BaseAddress = new Uri("http://localhost:5121") });

        var settings = new InfrastructureSettings { GameBridgeBaseUrl = "http://localhost:5121" };

        if (multi)
        {
            settings.Targets =
            [
                new BridgeTargetSettings { Name = "pc", BaseUrl = "http://pc:5121" },
                new BridgeTargetSettings { Name = "deck", BaseUrl = "http://deck:5121" }
            ];
        }

        configure?.Invoke(settings);
        return new GameTargets(settings, factory, _firstOwnTeam, _time, NullLogger<GameTargets>.Instance);
    }

    [Fact]
    public async Task None_connected_fails_naming_the_targets_tried()
    {
        var targets = Create();

        var read = await targets.SelectAsync(null, write: false);

        Assert.Null(read.Name);
        Assert.Contains("pc", read.Problem);
        Assert.Contains("deck", read.Problem);
        Assert.Contains("Nenhum jogo conectado", read.Problem);
        Assert.Null((await targets.GetAsync()).Active);
    }

    [Fact]
    public async Task A_game_open_without_a_save_is_not_connected()
    {
        _pc.Opened(null);
        var targets = Create();

        var overview = await targets.GetAsync();

        Assert.Null(overview.Active);
        Assert.True(overview.Targets.First(t => t.Name == "pc").Reachable);
        Assert.False(overview.Targets.First(t => t.Name == "pc").Connected);
        Assert.Contains("sem save", (await targets.SelectAsync(null, write: true)).Problem);
    }

    [Fact]
    public async Task One_connected_is_the_active_for_reads_and_writes()
    {
        _deck.Opened("Ituano");
        var targets = Create();

        Assert.Equal("deck", (await targets.SelectAsync(null, write: false)).Name);
        Assert.Equal("deck", (await targets.SelectAsync(null, write: true)).Name);

        var overview = await targets.GetAsync();
        Assert.Equal("deck", overview.Active);
        Assert.False(overview.Conflict);
        Assert.Equal("27.2.0", overview.Targets.First(t => t.Name == "deck").GameVersion);
        Assert.True(overview.Targets.First(t => t.Name == "deck").Active);
        Assert.False(overview.Targets.First(t => t.Name == "pc").Active);
    }

    [Fact]
    public async Task Two_connected_is_a_conflict_writes_are_refused_and_reads_need_a_target()
    {
        _pc.Opened("Save A");
        _deck.Opened("Save B");
        var targets = Create();

        var overview = await targets.GetAsync();
        Assert.True(overview.Conflict);
        Assert.Null(overview.Active);
        Assert.False(overview.SameSave);
        Assert.Contains("pc (save Save A) e deck (save Save B)", overview.Warning);
        Assert.DoesNotContain("Syncthing", overview.Warning);

        var write = await targets.SelectAsync(null, write: true);
        Assert.Null(write.Name);
        Assert.Contains("Dois jogos conectados", write.Problem);

        var read = await targets.SelectAsync(null, write: false);
        Assert.Null(read.Name);
        Assert.Contains("X-MCPFM-Target", read.Problem);

        Assert.Equal("deck", (await targets.SelectAsync("DECK", write: false)).Name);

        // A write takes no target of its own.
        Assert.Null((await targets.SelectAsync("pc", write: true)).Name);
    }

    [Fact]
    public async Task The_same_save_on_both_warns_about_Syncthing()
    {
        _pc.Opened("Ituano");
        _deck.Opened("ituano");
        var targets = Create();

        var overview = await targets.GetAsync();

        Assert.True(overview.Conflict);
        Assert.True(overview.SameSave);
        Assert.Contains("Syncthing", overview.Warning);
        Assert.Contains("MESMO save", overview.Warning);
    }

    [Fact]
    public async Task An_unknown_target_is_refused_and_a_write_cannot_pick_the_other_one()
    {
        _pc.Opened("Ituano");
        var targets = Create();

        Assert.Contains("desconhecido", (await targets.SelectAsync("laptop", write: false)).Problem);
        Assert.Equal("pc", (await targets.SelectAsync("pc", write: true)).Name);
        Assert.Contains("unico jogo conectado (pc)", (await targets.SelectAsync("deck", write: true)).Problem);
        Assert.Equal("deck", (await targets.SelectAsync("deck", write: false)).Name);
    }

    [Fact]
    public async Task The_probe_is_cached_for_a_few_seconds_and_dropped_by_a_failure()
    {
        _pc.Opened("Ituano");
        var targets = Create();

        await targets.GetAsync();
        await targets.GetAsync();
        Assert.Equal(1, _pc.Probes);

        _time.Advance(TimeSpan.FromSeconds(3));
        await targets.GetAsync();
        Assert.Equal(1, _pc.Probes);

        // A request to the game that failed drops what the probes saw.
        _pc.Closed = true;
        targets.Invalidate();
        Assert.Null((await targets.GetAsync()).Active);
        Assert.Equal(2, _pc.Probes);

        // The other game opens: picked up once the cache expires.
        _deck.Opened("Real Vilanova");
        Assert.Null((await targets.GetAsync()).Active);
        _time.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal("deck", (await targets.GetAsync()).Active);
    }

    [Fact]
    public async Task A_connected_game_that_stops_answering_in_time_is_busy_not_gone_for_a_while()
    {
        _pc.Opened("Ituano");
        _deck.Opened("Real Vilanova");
        var targets = Create();
        Assert.True((await targets.GetAsync()).Conflict);

        // A game processing Continue doesn't answer in time: the other doesn't become "the only one".
        _pc.Hangs = true;
        _time.Advance(TimeSpan.FromSeconds(10));
        var busy = await targets.GetAsync();
        Assert.True(busy.Conflict);

        // After the grace period it no longer counts.
        _time.Advance(TimeSpan.FromSeconds(70));
        var gone = await targets.GetAsync();
        Assert.False(gone.Conflict);
        Assert.Equal("deck", gone.Active);
    }

    [Fact]
    public async Task A_game_busy_with_a_request_of_the_api_stays_connected_past_the_grace()
    {
        _pc.Opened("Ituano");
        _deck.Opened("Real Vilanova");
        var targets = Create();
        Assert.True((await targets.GetAsync()).Conflict);

        // A get_tactics on the Deck takes over a minute: the Deck doesn't answer the probes meanwhile, but it isn't gone, so the
        // PC never becomes "the only one" (and never takes a write) while both hold a save.
        _deck.Hangs = true;

        using (targets.BeginRequest("deck"))
        {
            _time.Advance(TimeSpan.FromSeconds(90));
            var busy = await targets.GetAsync();
            Assert.True(busy.Conflict);
            Assert.True(busy.Targets.First(t => t.Name == "deck").Busy);
            Assert.Null((await targets.SelectAsync(null, write: true)).Name);
        }

        // The request over and the grace gone, a Deck that still doesn't answer no longer counts.
        _time.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal("pc", (await targets.GetAsync()).Active);
    }

    [Fact]
    public async Task Each_target_can_wait_longer_for_its_probe()
    {
        // The pc never answers (so only its deadline ends the probe, with no race against a slow answer on a loaded runner);
        // the deck answers after longer than the shared deadline but well inside its own.
        _pc.Opened(null);
        _pc.Hangs = true;
        _deck.Opened("Ituano");
        _deck.Delay = TimeSpan.FromMilliseconds(600);
        var targets = Create(configure: settings =>
        {
            settings.ProbeTimeoutMs = 200;
            settings.Targets[1].ProbeTimeoutMs = 30000;
        });

        var overview = await targets.GetAsync();

        Assert.Equal("deck", overview.Active);
        Assert.False(overview.Targets.First(t => t.Name == "pc").Reachable);
        Assert.True(overview.Targets.First(t => t.Name == "pc").Busy);

        // With none connected, the reason names the target that didn't answer in time apart from a closed one.
        _deck.Save = null;
        _time.Advance(TimeSpan.FromSeconds(5));
        Assert.Contains("pc: nao respondeu a tempo", (await targets.SelectAsync(null, write: false)).Problem);
    }

    [Fact]
    public void Each_target_keeps_its_own_state_of_the_users_team()
    {
        var targets = Create();

        Assert.Same(_firstOwnTeam, targets.OwnTeamOf("pc"));
        Assert.NotSame(targets.OwnTeamOf("pc"), targets.OwnTeamOf("deck"));
        Assert.Same(targets.OwnTeamOf("deck"), targets.OwnTeamOf("DECK"));

        targets.OwnTeamOf("deck").IsLost = true;
        Assert.False(targets.OwnTeamOf("pc").IsLost);
    }

    [Fact]
    public async Task Without_targets_the_single_bridge_is_the_one_target_named_default()
    {
        _pc.Opened("Ituano");
        var targets = Create(multi: false);

        Assert.False(targets.IsMultiTarget);
        Assert.Equal(["default"], targets.Names);
        Assert.Equal("GameBridge", targets.ClientNameOf("default"));
        Assert.Equal("GameBridge", targets.ClientNameOf(null));
        Assert.Equal("default", (await targets.GetAsync()).Active);
    }

    [Fact]
    public void Target_names_must_be_distinct()
    {
        var settings = new InfrastructureSettings
        {
            GameBridgeBaseUrl = "http://localhost:5121",
            Targets = [new BridgeTargetSettings { Name = "pc", BaseUrl = "http://a" }, new BridgeTargetSettings { Name = "PC", BaseUrl = "http://b" }]
        };

        Assert.Throws<InvalidOperationException>(() =>
            new GameTargets(settings, Substitute.For<IHttpClientFactory>(), new OwnTeamState(), TimeProvider.System, NullLogger<GameTargets>.Instance));
    }
}

// The real API with two targets whose plugins are fakes: what each request does to them.
public sealed class MultiTargetApiTests : IDisposable
{
    private readonly FakePlugin _pc = new();
    private readonly FakePlugin _deck = new();
    private readonly FakeTimeProvider _time = new();
    private readonly WebApplicationFactory<Program> _api;

    public MultiTargetApiTests()
    {
        _api = new ApiFactory().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(Environments.Development);
            builder.UseSetting("InfrastructureSettings:Targets:0:Name", "pc");
            builder.UseSetting("InfrastructureSettings:Targets:0:BaseUrl", "http://pc.test:5121");
            builder.UseSetting("InfrastructureSettings:Targets:0:HostHeader", "localhost:5121");
            builder.UseSetting("InfrastructureSettings:Targets:0:Token", "pc-secret");
            builder.UseSetting("InfrastructureSettings:Targets:1:Name", "deck");
            builder.UseSetting("InfrastructureSettings:Targets:1:BaseUrl", "http://deck.test:5121");
            builder.UseSetting("InfrastructureSettings:Targets:1:Token", "deck-secret");

            builder.ConfigureServices(services =>
            {
                services.AddSingleton<TimeProvider>(_time);
                services.AddHttpClient("GameBridge:pc").ConfigurePrimaryHttpMessageHandler(() => _pc);
                services.AddHttpClient("GameBridge:deck").ConfigurePrimaryHttpMessageHandler(() => _deck);
            });
        });
    }

    public void Dispose() => _api.Dispose();

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string? target = null, string? body = null)
    {
        using var client = _api.CreateClient();
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Host = "localhost:5120";
        request.Headers.Add(RequireMcpClientForWrites.HeaderName, RequireMcpClientForWrites.HeaderValue);

        if (target is not null)
        {
            request.Headers.Add(SelectsGameTarget.HeaderName, target);
        }

        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        return await client.SendAsync(request);
    }

    private static int GameRequests(FakePlugin plugin)
    {
        return plugin.Requests.Count(request => !request.Path.StartsWith("/status", StringComparison.Ordinal)
                                                && !request.Path.StartsWith("/session", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Targets_endpoint_lists_each_game_without_tokens()
    {
        _pc.Opened("Ituano");
        _deck.Opened(null);

        using var response = await SendAsync(HttpMethod.Get, "/api/v1/targets");
        var text = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain("secret", text);
        using var json = JsonDocument.Parse(text);
        Assert.Equal("pc", json.RootElement.GetProperty("active").GetString());
        var targets = json.RootElement.GetProperty("targets").EnumerateArray().ToList();
        Assert.Equal(["pc", "deck"], targets.Select(t => t.GetProperty("name").GetString()));
        Assert.True(targets[0].GetProperty("saveLoaded").GetBoolean());
        Assert.Equal("Ituano", targets[0].GetProperty("saveName").GetString());
        Assert.Equal("27.2.0", targets[0].GetProperty("gameVersion").GetString());
        Assert.True(targets[1].GetProperty("reachable").GetBoolean());
        Assert.False(targets[1].GetProperty("saveLoaded").GetBoolean());
    }

    [Fact]
    public async Task A_read_goes_to_the_active_game_with_its_token()
    {
        _pc.Opened("Ituano");

        using var response = await SendAsync(HttpMethod.Get, "/api/v1/training");

        Assert.True(GameRequests(_pc) > 0);
        Assert.Equal(0, GameRequests(_deck));
        Assert.All(_pc.Requests, request => Assert.Equal("pc-secret", request.Headers["X-MCPFM-Token"]));
        Assert.All(_deck.Requests, request => Assert.Equal("deck-secret", request.Headers["X-MCPFM-Token"]));
        _ = response;
    }

    [Fact]
    public async Task Nothing_connected_answers_503_naming_the_targets()
    {
        using var response = await SendAsync(HttpMethod.Get, "/api/v1/training");
        var text = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Contains("Nenhum jogo conectado", text);
        Assert.Contains("pc", text);
        Assert.Contains("deck", text);
    }

    [Fact]
    public async Task In_a_conflict_a_read_needs_a_target_by_header_or_query()
    {
        _pc.Opened("Ituano");
        _deck.Opened("Real Vilanova");

        using var without = await SendAsync(HttpMethod.Get, "/api/v1/training");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, without.StatusCode);
        Assert.Contains("Dois jogos conectados", await without.Content.ReadAsStringAsync());
        Assert.Equal(0, GameRequests(_pc) + GameRequests(_deck));

        using var byHeader = await SendAsync(HttpMethod.Get, "/api/v1/training", target: "deck");
        Assert.True(GameRequests(_deck) > 0);
        Assert.Equal(0, GameRequests(_pc));

        using var byQuery = await SendAsync(HttpMethod.Get, "/api/v1/training?target=pc");
        Assert.True(GameRequests(_pc) > 0);
        _ = byHeader;
        _ = byQuery;
    }

    [Fact]
    public async Task An_unknown_target_is_a_bad_request()
    {
        _pc.Opened("Ituano");

        using var response = await SendAsync(HttpMethod.Get, "/api/v1/training", target: "laptop");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, GameRequests(_pc));
    }

    [Fact]
    public async Task In_a_conflict_a_write_is_refused_even_naming_a_target()
    {
        _pc.Opened("Ituano");
        _deck.Opened("Real Vilanova");
        const string body = "{\"players\":[{\"playerId\":1,\"intensity\":1}]}";

        using var plain = await SendAsync(HttpMethod.Post, "/api/v1/training", body: body);
        using var named = await SendAsync(HttpMethod.Post, "/api/v1/training", target: "pc", body: body);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, plain.StatusCode);
        Assert.Contains("pc (save Ituano) e deck (save Real Vilanova)", await plain.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.ServiceUnavailable, named.StatusCode);
        Assert.Equal(0, GameRequests(_pc) + GameRequests(_deck));
    }

    [Fact]
    public async Task The_status_names_the_device_and_warns_of_a_conflict()
    {
        _pc.Opened("Ituano");
        _deck.Opened("Ituano");

        using var response = await SendAsync(HttpMethod.Get, "/api/v1/status");
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var target = json.RootElement.GetProperty("target");
        Assert.True(target.GetProperty("conflict").GetBoolean());
        Assert.Equal(["pc", "deck"], target.GetProperty("connected").EnumerateArray().Select(t => t.GetString()));
        var warnings = string.Join(" ", json.RootElement.GetProperty("warnings").EnumerateArray().Select(w => w.GetString()));
        Assert.Contains("Syncthing", warnings);
    }

    [Fact]
    public async Task The_status_of_the_active_game_says_which_device_it_read()
    {
        _deck.Opened("Ituano");

        using var response = await SendAsync(HttpMethod.Get, "/api/v1/status");
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        var target = json.RootElement.GetProperty("target");
        Assert.Equal("deck", target.GetProperty("name").GetString());
        Assert.Equal("deck", target.GetProperty("active").GetString());
        Assert.False(target.TryGetProperty("conflict", out var conflict) && conflict.GetBoolean());
    }

    [Fact]
    public async Task The_target_is_chosen_when_the_request_gets_its_turn_not_before_it_waits()
    {
        _pc.Opened("Ituano");
        using (await SendAsync(HttpMethod.Get, "/api/v1/targets"))
        {
        }

        var gate = _api.Services.GetRequiredService<GameGate>();
        await gate.WaitAsync(CancellationToken.None);
        Task<HttpResponseMessage> waiting;

        try
        {
            waiting = SendAsync(HttpMethod.Get, "/api/v1/training");
            await Task.Delay(200);

            // While it waits, the PC closes and the Deck opens.
            _pc.Closed = true;
            _deck.Opened("Real Vilanova");
            _time.Advance(TimeSpan.FromSeconds(5));
        }
        finally
        {
            gate.Release();
        }

        using var response = await waiting;
        Assert.True(GameRequests(_deck) > 0);
        Assert.Equal(0, GameRequests(_pc));
    }

    [Fact]
    public async Task A_failed_request_drops_the_probe_so_the_switch_is_seen_at_once()
    {
        _pc.Opened("Ituano");
        using var first = await SendAsync(HttpMethod.Get, "/api/v1/targets");
        var probes = _pc.Probes;

        // Cached: no new probe.
        using var cached = await SendAsync(HttpMethod.Get, "/api/v1/targets");
        Assert.Equal(probes, _pc.Probes);

        // The game closes and the deck opens; the first request that fails to reach the pc drops the cache.
        _pc.Closed = true;
        _deck.Opened("Real Vilanova");
        using var failing = await SendAsync(HttpMethod.Get, "/api/v1/training");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, failing.StatusCode);

        using var after = await SendAsync(HttpMethod.Get, "/api/v1/targets");
        using var json = JsonDocument.Parse(await after.Content.ReadAsStringAsync());
        Assert.Equal("deck", json.RootElement.GetProperty("active").GetString());
        _ = first;
        _ = cached;
    }
}
