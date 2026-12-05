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

    public OwnTeamTests()
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(_game) { BaseAddress = new Uri("http://localhost:5121") });
        _bridge = new GameBridge(factory, NullLogger<GameBridge>.Instance);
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

        Assert.Equal(2, _game.Requests.Count);
        Assert.True(IsRestore(_game.Requests[0]));
        Assert.Equal(HttpMethod.Post, _game.Methods[1]);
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

    private static bool IsRestore(string request)
    {
        return request.Contains("ref=", StringComparison.Ordinal);
    }

    private sealed class FakeGame : HttpMessageHandler
    {
        private readonly object _lock = new();

        public List<string> Requests { get; } = [];
        public List<HttpMethod> Methods { get; } = [];
        public bool Failing { get; set; }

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

            return Failing
                ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("busy") }
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
        }
    }
}
