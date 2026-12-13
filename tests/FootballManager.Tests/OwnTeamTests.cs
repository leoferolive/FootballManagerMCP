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

        // The team is put back once (the restore, then the game is asked whose team is current), before the first read; the
        // second read goes straight through.
        Assert.Equal(4, _game.Requests.Count);
        Assert.True(IsRestore(_game.Requests[0]));
        Assert.False(IsRestore(_game.Requests[2]));
        Assert.False(IsRestore(_game.Requests[3]));
    }

    [Fact]
    public async Task A_write_also_waits_for_the_team_to_be_put_back()
    {
        _game.Failing = true;
        await Assert.ThrowsAsync<GameUnavailableException>(() => OwnTeam.RestoreAsync(_bridge));
        _game.Failing = false;
        _game.Clear();

        await _bridge.WriteAsync<object>("/set?path=X&value=1&confirm=true", CancellationToken.None);

        // The team is put back first (and checked), then the write's date is read (/write-check), then the write itself.
        Assert.Equal(4, _game.Requests.Count);
        Assert.True(IsRestore(_game.Requests[0]));
        Assert.StartsWith("/write-check", _game.Requests[2]);
        Assert.Equal(HttpMethod.Post, _game.Methods[3]);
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
        Assert.Equal(5, _game.Requests.Count);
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
        Assert.True(IsRestore(_game.Requests[^2]));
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

        Assert.Equal(3, _game.Requests.Count);
        Assert.True(IsRestore(_game.Requests[0]));
        Assert.False(_bridge.OwnTeamState.IsLost);
    }

    // The game answers the restore but doesn't apply it: the flag isn't cleared on an answer alone.
    [Fact]
    public async Task A_restore_the_game_answers_but_doesnt_apply_is_detected()
    {
        _game.Current = 9;
        _game.RestoreIgnored = true;

        var failure = await Assert.ThrowsAsync<OwnTeamNotRestoredException>(() => OwnTeam.RestoreAsync(_bridge));

        Assert.Contains("still not the user's own", failure.Message);
        Assert.True(_bridge.OwnTeamState.IsLost);

        // The next request tries again, and once the game applies it, goes through.
        _game.RestoreIgnored = false;
        _game.Clear();
        await ReadAsync();

        Assert.False(_bridge.OwnTeamState.IsLost);
        Assert.True(IsRestore(_game.Requests[0]));
    }

    // A read of another team the client gave up on (cancelled here) can still be applied by the plugin after the restore.
    [Fact]
    public async Task A_stale_read_applied_after_the_restore_is_healed_by_the_next_request()
    {
        _game.Current = 1;
        using var cancel = new CancellationTokenSource();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => OwnTeam.ReadOtherTeamAsync<int>(_bridge, async () =>
        {
            await cancel.CancelAsync();
            cancel.Token.ThrowIfCancellationRequested();
            return 0;
        }));

        Assert.False(_bridge.OwnTeamState.IsLost);

        // The plugin gets to the stale read now: the other team is current again.
        _game.Current = 9;
        _game.Clear();
        await ReadAsync();

        // Checked first, found moved, put back (and checked), then the read.
        Assert.Equal(4, _game.Requests.Count);
        Assert.False(IsRestore(_game.Requests[0]));
        Assert.True(IsRestore(_game.Requests[1]));
        Assert.Equal(1, _game.Current);
        Assert.False(_bridge.OwnTeamState.IsLost);
    }

    // A league's clubs are read in parallel: the first to end must not restore (and fail to verify) under the others.
    [Fact]
    public async Task Parallel_reads_of_other_teams_restore_once_when_the_last_ends()
    {
        _game.Current = 1;
        var releaseFirst = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseSecond = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var first = OwnTeam.ReadOtherTeamAsync(_bridge, async () =>
        {
            await releaseFirst.Task;
            return "a";
        });

        var second = OwnTeam.ReadOtherTeamAsync(_bridge, async () =>
        {
            started.SetResult();
            await releaseSecond.Task;
            return "b";
        });

        await started.Task;
        _game.Current = 9;

        releaseFirst.SetResult();
        Assert.Equal("a", await first);
        Assert.Empty(_game.Requests);

        releaseSecond.SetResult();
        Assert.Equal("b", await second);

        Assert.Single(_game.Requests, IsRestore);
        Assert.Equal(1, _game.Current);
        Assert.False(_bridge.OwnTeamState.IsLost);
    }

    // A restore that doesn't take after a successful read keeps that read's answer: the team is marked lost for the next request.
    [Fact]
    public async Task A_verification_that_fails_after_a_read_keeps_its_answer()
    {
        _game.Current = 9;
        _game.RestoreIgnored = true;

        var result = await OwnTeam.ReadOtherTeamAsync(_bridge, () => Task.FromResult(42));

        Assert.Equal(42, result);
        Assert.True(_bridge.OwnTeamState.IsLost);
    }

    // get_team inside the window of an earlier read the client gave up on: its parallel reads aren't refused for the team they set.
    [Fact]
    public async Task Reads_inside_another_teams_read_are_not_checked_even_in_the_stale_window()
    {
        _game.Current = 1;
        _bridge.OwnTeamState.StaleUntil = Environment.TickCount64 + 60_000;

        await OwnTeam.ReadOtherTeamAsync(_bridge, async () =>
        {
            _game.Current = 9;
            await Task.WhenAll(ReadAsync(), ReadAsync(), ReadAsync());
            return 0;
        });

        // Three reads without checks, then the restore and its check.
        Assert.Equal(5, _game.Requests.Count);
        Assert.False(_bridge.OwnTeamState.IsLost);
        Assert.Equal(1, _game.Current);
    }

    [Fact]
    public async Task A_game_that_doesnt_say_the_ids_passes_the_check()
    {
        Assert.True(await OwnTeam.IsOwnTeamCurrentAsync(_bridge, CancellationToken.None));
    }

    [Fact]
    public async Task After_a_read_that_finished_requests_dont_check_the_current_team()
    {
        _game.Current = 1;
        await OwnTeam.ReadOtherTeamAsync(_bridge, () => Task.FromResult(1));
        _game.Clear();

        await ReadAsync();

        Assert.Single(_game.Requests);
    }

    [Fact]
    public async Task A_failed_read_of_another_team_still_puts_the_team_back()
    {
        _game.Current = 9;

        await Assert.ThrowsAsync<InvalidOperationException>(() => OwnTeam.ReadOtherTeamAsync<int>(
            _bridge, () => throw new InvalidOperationException("boom")));

        Assert.Equal(1, _game.Current);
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

        // The game's current team and the user's (ids); null: the game says nothing of them. A restore makes the user's current,
        // unless it's ignored (answered but not applied).
        public int? Current { get; set; }
        public int Own { get; set; } = 1;
        public bool RestoreIgnored { get; set; }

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

            if (IsRestore(path) && !RestoreIgnored && Current is not null)
            {
                Current = Own;
            }

            if (Failing || (FailRestoreOnly && IsRestore(path)))
            {
                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("busy") };
            }

            // Lists of teams hold one team (id 5); every other list is empty and every other record has no values.
            var body = path.StartsWith("/write-check", StringComparison.Ordinal)
                ? "{\"allowed\":true,\"date\":\"2028-07-11\"}"
                : Current is { } current && Uri.UnescapeDataString(path).Contains("Club.MainTeam.UniqueId", StringComparison.Ordinal)
                ? $"{{\"values\":{{\"Team.UniqueId\":{current},\"Club.MainTeam.UniqueId\":{Own}}}}}"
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
