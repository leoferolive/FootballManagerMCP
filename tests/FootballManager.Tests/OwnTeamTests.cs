using System.Net;
using System.Text;
using FootballManager.Application.Exceptions;
using FootballManager.Infrastructure.Clients;
using FootballManager.Infrastructure.Dtos;
using FootballManager.Infrastructure.Dtos.Players;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FootballManager.Tests;

public class OwnTeamTests
{
    private readonly FakeGame _game = new();
    private readonly GameBridge _bridge;

    static OwnTeamTests()
    {
        FootballManager.Api.Mappings.MapsterSetup.Ensure();
    }

    public OwnTeamTests()
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(_game) { BaseAddress = new Uri("http://localhost:5121") });
        _bridge = new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState());
    }

    private Task ReadAsync()
    {
        return _bridge.GetListAsync<BridgePlayerDto>(BridgeQuery.FromHuman().List("Club.MainTeam.Players"), CancellationToken.None);
    }

    [Fact]
    public async Task When_nothing_failed_a_read_costs_no_extra_call()
    {
        await ReadAsync();
        await ReadAsync();

        Assert.Equal(2, _game.Requests.Count);
        Assert.DoesNotContain(_game.Requests, IsRestore);
    }

    [Fact]
    public async Task A_failed_restore_is_retried_before_the_next_read()
    {
        _game.Failing = true;
        await Assert.ThrowsAsync<GameUnavailableException>(() => OwnTeam.RestoreAsync(_bridge));
        _game.Failing = false;
        _game.Clear();

        await ReadAsync();
        await ReadAsync();

        // The team is put back once, before the first read; the second read goes straight through.
        Assert.Equal(3, _game.Requests.Count);
        Assert.True(IsRestore(_game.Requests[0]));
        Assert.False(IsRestore(_game.Requests[1]));
        Assert.False(IsRestore(_game.Requests[2]));
    }

    [Fact]
    public async Task A_write_also_waits_for_the_team_to_be_put_back()
    {
        _game.Failing = true;
        await Assert.ThrowsAsync<GameUnavailableException>(() => OwnTeam.RestoreAsync(_bridge));
        _game.Failing = false;
        _game.Clear();

        await _bridge.WriteAsync<object>("/set?path=X&value=1&confirm=true", CancellationToken.None);

        // The team is put back first, then the write's date is read (/write-check), then the write itself.
        Assert.Equal(3, _game.Requests.Count);
        Assert.True(IsRestore(_game.Requests[0]));
        Assert.StartsWith("/write-check", _game.Requests[1]);
        Assert.Equal(HttpMethod.Post, _game.Methods[2]);
    }

    [Fact]
    public async Task When_the_team_cant_be_put_back_the_request_is_refused_without_reaching_the_game()
    {
        _game.Failing = true;
        await Assert.ThrowsAsync<GameUnavailableException>(() => OwnTeam.RestoreAsync(_bridge));
        _game.Clear();

        var refused = await Assert.ThrowsAsync<GameUnavailableException>(ReadAsync);

        Assert.Contains("current team", refused.Message);
        Assert.Single(_game.Requests);
        Assert.True(IsRestore(_game.Requests[0]));

        // Once the game answers again, the next request heals and goes through.
        _game.Failing = false;
        await ReadAsync();
    }

    [Fact]
    public async Task Reads_in_parallel_put_the_team_back_once()
    {
        _game.Failing = true;
        await Assert.ThrowsAsync<GameUnavailableException>(() => OwnTeam.RestoreAsync(_bridge));
        _game.Failing = false;
        _game.Clear();

        await Task.WhenAll(ReadAsync(), ReadAsync(), ReadAsync());

        Assert.Single(_game.Requests, IsRestore);
        Assert.Equal(4, _game.Requests.Count);
    }

    // With the game frozen, each attempt can take its whole timeout: requests that waited through a failed one are
    // refused with it, not trying again.
    [Fact]
    public async Task Reads_in_parallel_with_the_game_failing_try_once_and_all_are_refused()
    {
        _game.Failing = true;
        await Assert.ThrowsAsync<GameUnavailableException>(() => OwnTeam.RestoreAsync(_bridge));
        _game.Clear();

        // The game holds the first attempt until all three have started, as when it's frozen: otherwise the first can
        // fail before the others arrive, and those then rightly try again.
        _game.Hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reads = new[] { ReadAsync(), ReadAsync(), ReadAsync() };
        _game.Hold.SetResult();

        foreach (var read in reads)
        {
            var refused = await Assert.ThrowsAsync<GameUnavailableException>(() => read);
            Assert.Contains("which team is active", refused.Message);
            Assert.Contains("busy", refused.Message);
        }

        Assert.Single(_game.Requests);
        Assert.True(IsRestore(_game.Requests[0]));
    }

    [Fact]
    public async Task A_request_cancelled_while_waiting_leaves_the_gate_free()
    {
        _game.Failing = true;
        await Assert.ThrowsAsync<GameUnavailableException>(() => OwnTeam.RestoreAsync(_bridge));
        _game.Failing = false;
        _game.Clear();

        using var cancelled = new CancellationTokenSource();
        await _bridge.OwnTeamState.Gate.WaitAsync();
        var waiting = _bridge.GetListAsync<BridgePlayerDto>(BridgeQuery.FromHuman().List("X"), cancelled.Token);
        await cancelled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
        _bridge.OwnTeamState.Gate.Release();

        await ReadAsync();

        Assert.Equal(1, _bridge.OwnTeamState.Gate.CurrentCount);
        Assert.False(_bridge.OwnTeamState.IsLost);
    }

    // The season read passes other teams as "ref" contexts: they must not look like a lost team to the bridge.
    [Fact]
    public async Task A_team_read_puts_the_team_back_itself_and_its_own_reads_trigger_no_restore()
    {
        var teams = new TeamsBridgeClient(
            _bridge, new GameVocabulary(_bridge), new DatabaseSearchBridgeClient(_bridge, new SearchedRecords()));

        await teams.GetSeasonAsync(5, []);

        // Only the one restore of the finally; nothing was lost before.
        Assert.Single(_game.Requests, IsRestore);
        Assert.True(IsRestore(_game.Requests[^1]));
        Assert.False(_bridge.OwnTeamState.IsLost);
    }

    // The restore fails only for the season read's finally: the read's own answer is lost with it, the team is marked
    // lost, and the next read puts it back before going on.
    [Fact]
    public async Task A_team_read_whose_restore_fails_leaves_the_next_request_to_heal_it()
    {
        var teams = new TeamsBridgeClient(
            _bridge, new GameVocabulary(_bridge), new DatabaseSearchBridgeClient(_bridge, new SearchedRecords()));
        _game.FailRestoreOnly = true;

        await Assert.ThrowsAsync<GameUnavailableException>(() => teams.GetSeasonAsync(5, []));
        Assert.True(_bridge.OwnTeamState.IsLost);

        _game.FailRestoreOnly = false;
        _game.Clear();
        await ReadAsync();

        Assert.Equal(2, _game.Requests.Count);
        Assert.True(IsRestore(_game.Requests[0]));
        Assert.False(_bridge.OwnTeamState.IsLost);
    }

    [Fact]
    public async Task The_state_is_shared_across_bridges()
    {
        var state = new OwnTeamState();
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(_game) { BaseAddress = new Uri("http://localhost:5121") });
        var first = new GameBridge(factory, NullLogger<GameBridge>.Instance, state);
        var second = new GameBridge(factory, NullLogger<GameBridge>.Instance, state);

        _game.Failing = true;
        await Assert.ThrowsAsync<GameUnavailableException>(() => OwnTeam.RestoreAsync(first));
        _game.Failing = false;
        _game.Clear();

        await second.GetListAsync<BridgePlayerDto>(BridgeQuery.FromHuman().List("Club.MainTeam.Players"), CancellationToken.None);

        Assert.True(IsRestore(_game.Requests[0]));
    }

    // The restore passes the club's own team as the "team" context, with nothing to list.
    private static bool IsRestore(string request)
    {
        return Uri.UnescapeDataString(request).Contains("ref=team:Club.MainTeam&", StringComparison.Ordinal)
            || Uri.UnescapeDataString(request).EndsWith("ref=team:Club.MainTeam", StringComparison.Ordinal);
    }

    private sealed class FakeGame : HttpMessageHandler
    {
        private readonly object _lock = new();

        public List<string> Requests { get; } = [];
        public List<HttpMethod> Methods { get; } = [];
        public bool Failing { get; set; }
        public bool FailRestoreOnly { get; set; }
        public TaskCompletionSource? Hold { get; set; }

        public void Clear()
        {
            Requests.Clear();
            Methods.Clear();
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (_lock)
            {
                Requests.Add(request.RequestUri!.PathAndQuery);
                Methods.Add(request.Method);
            }

            await Task.Yield();

            if (Hold is { } hold)
            {
                await hold.Task;
            }

            var path = request.RequestUri.PathAndQuery;

            if (Failing || (FailRestoreOnly && IsRestore(path)))
            {
                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("busy") };
            }

            // Lists of teams hold one team (id 5); every other list is empty and every other record has no values.
            var body = path.StartsWith("/write-check", StringComparison.Ordinal)
                ? "{\"allowed\":true,\"date\":\"2028-07-11\"}"
                : path.StartsWith("/enums", StringComparison.Ordinal)
                ? "{" + string.Join(",", FootballManager.Infrastructure.Constants.TacticConstants.Enums.Select(name => $"\"{name}\":{{}}")) + "}"
                : path.Contains("list=", StringComparison.Ordinal)
                ? Uri.UnescapeDataString(path) is var plain && plain.Contains("TeamList", StringComparison.Ordinal) && !plain.Contains("FixtureList", StringComparison.Ordinal)
                    ? "{\"count\":1,\"items\":[{\"values\":{\"UniqueId\":5,\"Name\":\"Other\"}}]}"
                    : "{\"count\":0,\"items\":[]}"
                : "{}";

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }
}
