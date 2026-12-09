using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentResults;
using FootballManager.Api.Extensions;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Application.Services;
using FootballManager.Domain.Flow;
using FootballManager.Domain.Status;
using FootballManager.Infrastructure.Clients;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FootballManager.Tests;

/// <summary>continue_game's plugin client (what it reads and sends) and its endpoint (dry run, plan token, apply).</summary>
public class ContinueGameEndpointTests
{
    // ---- the plugin client

    private const string Idle =
        """{"allowed":true,"saveLoaded":true,"continueState":"CanContinue","liveMatch":false,"duringMatchAnswered":true,"date":"2028-07-11"}""";

    private static (GameFlowBridgeClient Client, RouteHandler Handler) Plugin(
        Func<string, string> answer, Func<string, HttpStatusCode>? status = null, OwnTeamState? ownTeam = null)
    {
        var handler = new RouteHandler(answer, status);
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(handler) { BaseAddress = new Uri("http://localhost:5121") });
        var bridge = new GameBridge(factory, NullLogger<GameBridge>.Instance, ownTeam ?? new OwnTeamState());

        return (new GameFlowBridgeClient(bridge), handler);
    }

    private static string Answer(string path, string human = """{"values":{"ManagerResponseRequiredCount":0,"NumberUnreadMessages":2,"Team.NextFixture.FixtureDate":"2028-07-14","Team.NextFixture":{"$ref":"Fixture"}}}""")
    {
        return path switch
        {
            _ when path.StartsWith("/write-check") => Idle,
            _ when path.StartsWith("/get?root=game") => """{"values":{"CurrentGameDate":"2028-07-11","GameProcessing":false}}""",
            _ when path.StartsWith("/get?root=Human") || path.StartsWith("/get?root=human") => human,
            _ => "{}"
        };
    }

    [Fact]
    public async Task The_client_reads_the_flow_from_the_plugin()
    {
        var (client, handler) = Plugin(path => Answer(path));

        var snapshot = await client.ReadAsync();

        Assert.True(snapshot.SaveLoaded);
        Assert.Equal("CanContinue", snapshot.State);
        Assert.Equal(new DateOnly(2028, 7, 11), snapshot.Date);
        Assert.False(snapshot.Processing);
        Assert.Equal(2, snapshot.Unread);
        Assert.Equal(0, snapshot.MustRespond);
        Assert.Equal(new DateOnly(2028, 7, 14), snapshot.NextMatchDate);
        Assert.False(snapshot.NoFixture);
        Assert.False(snapshot.LiveMatch);
        Assert.Equal("2028-07-11", snapshot.RawDate);
        Assert.True(snapshot.IsComplete);
        Assert.Contains(handler.Paths, path => path.Contains("ManagerResponseRequiredCount") && path.Contains("NumberUnreadMessages"));
        Assert.DoesNotContain(handler.Paths, path => path.StartsWith("/continue"));
    }

    [Fact]
    public async Task A_team_without_a_next_fixture_is_no_match_ahead_not_unknown()
    {
        var (client, _) = Plugin(path => Answer(path, """{"values":{"ManagerResponseRequiredCount":0,"NumberUnreadMessages":0,"Team.NextFixture":{"$type":"SI.Bindable.NullReference"}}}"""));

        var snapshot = await client.ReadAsync();

        Assert.True(snapshot.NoFixture);
        Assert.Null(snapshot.NextMatchDate);
        Assert.True(snapshot.IsComplete);
    }

    [Fact]
    public async Task A_next_fixture_the_game_did_not_answer_is_unknown_not_none()
    {
        var (client, _) = Plugin(path => Answer(path, """{"values":{"ManagerResponseRequiredCount":0,"NumberUnreadMessages":0},"pending":["Team.NextFixture.FixtureDate","Team.NextFixture"]}"""));

        var snapshot = await client.ReadAsync();

        Assert.False(snapshot.NoFixture);
        Assert.Null(snapshot.NextMatchDate);
        Assert.False(snapshot.IsComplete);
    }

    [Fact]
    public async Task A_live_signal_that_never_answered_is_not_no_match()
    {
        var (client, _) = Plugin(path => path.StartsWith("/write-check")
            ? """{"allowed":true,"saveLoaded":true,"continueState":"CanContinue","liveMatch":false,"duringMatchAnswered":false,"date":"2028-07-11"}"""
            : Answer(path));

        Assert.Null((await client.ReadAsync()).LiveMatch);
    }

    [Fact]
    public async Task Without_a_save_only_the_state_is_read()
    {
        var (client, handler) = Plugin(path => path.StartsWith("/write-check") ? """{"allowed":false,"saveLoaded":false,"continueState":null}""" : Answer(path));

        var snapshot = await client.ReadAsync();

        Assert.False(snapshot.SaveLoaded);
        Assert.DoesNotContain(handler.Paths, path => path.StartsWith("/get"));
    }

    [Fact]
    public async Task Each_click_is_a_guarded_write_carrying_the_date_it_was_decided_on()
    {
        var (client, handler) = Plugin(_ => """{"pressed":true}""");

        await client.PressAsync("2028-07-11", "CanContinue");
        await client.PressAsync("2028-07-12", "Messages");

        var presses = handler.Paths.Where(path => path.StartsWith("/continue")).ToList();
        Assert.Equal(2, presses.Count);
        Assert.Contains("expectDate=2028-07-11", presses[0]);
        Assert.Contains("expectDate=2028-07-12", presses[1]);
        Assert.Contains("expectState=CanContinue", presses[0]);
        Assert.Contains("expectState=Messages", presses[1]);
        Assert.All(presses, path =>
        {
            Assert.Contains("confirm=true", path);
            Assert.DoesNotContain("dryRun", path);
        });
        Assert.Equal(2, handler.Requests.Count(r => r.Method == HttpMethod.Post && r.Headers.ContainsKey("X-MCPFM-Write")));
        // The date is each click's own: the request's first date is never stamped on the next click.
        Assert.DoesNotContain(handler.Paths, path => path.StartsWith("/write-check"));
    }

    [Fact]
    public async Task A_click_not_sent_because_the_users_team_could_not_be_put_back_says_so()
    {
        var lost = new OwnTeamState { IsLost = true };
        var (client, handler) = Plugin(_ => "boom", _ => HttpStatusCode.InternalServerError, lost);

        var failure = await Assert.ThrowsAsync<GameRejectedException>(() => client.PressAsync("2028-07-11", "CanContinue"));

        Assert.Contains("Nothing was pressed", failure.Message);
        Assert.DoesNotContain("may have been sent", failure.Message);
        Assert.DoesNotContain(handler.Paths, path => path.StartsWith("/continue"));
    }

    [Fact]
    public async Task A_click_the_plugin_refuses_is_rejected_with_its_reason()
    {
        var (client, _) = Plugin(_ => "A match is being played; writes are refused until it's over.", _ => HttpStatusCode.BadRequest);

        var failure = await Assert.ThrowsAsync<GameRejectedException>(() => client.PressAsync("2028-07-11", "CanContinue"));
        Assert.Contains("A match is being played", failure.Message);
    }

    [Fact]
    public async Task A_plugin_without_continue_is_incompatible()
    {
        var (client, _) = Plugin(_ => "Unknown endpoint.", _ => HttpStatusCode.NotFound);

        await Assert.ThrowsAsync<GameIncompatibleException>(() => client.PressAsync("2028-07-11", "CanContinue"));
    }

    // ---- the endpoint

    private sealed class Rig : IAsyncDisposable
    {
        private readonly WebApplicationFactory<Program> _factory;

        public Rig(bool required = true)
        {
            var status = Substitute.For<IStatusGameClient>();
            status.ReadAsync(default).ReturnsForAnyArgs(Task.FromResult(new GameReadings
            {
                Date = new DateOnly(2028, 7, 11),
                Save = new SaveStatus { Loaded = true, Name = "Copy", IsInvestigationSave = false },
                Team = "Real Vilanova"
            }));

            Service.ContinueAsync(default, default, default, default, default, default).ReturnsForAnyArgs(call =>
            {
                var applied = call.ArgAt<bool>(3);
                var key = "key";

                if (applied && call.ArgAt<Func<string, bool>?>(5) is { } matches && !matches(key))
                {
                    return Result.Fail<ContinueRun>(new PlanChangedError("The flow changed."));
                }

                var snapshot = new FlowSnapshot { Date = new DateOnly(2028, 7, 11), State = "CanContinue", Unread = 0, MustRespond = 0, NextMatchDate = new DateOnly(2028, 7, 20), LiveMatch = false, Processing = false };

                return Result.Ok(new ContinueRun
                {
                    Applied = applied,
                    Until = ContinueUntil.NextEvent,
                    MaxPresses = 30,
                    Before = snapshot,
                    After = snapshot,
                    Presses = applied ? 3 : 0,
                    Settled = applied ? 3 : 0,
                    StoppedBecause = applied ? ContinueStop.NewMessage : ContinueStop.None,
                    StopDetail = "x",
                    StepKey = key
                });
            });

            _factory = new ApiFactory().WithWebHostBuilder(builder =>
            {
                builder.UseSetting("PlanTokens:Required", required ? "true" : "false");
                builder.ConfigureTestServices(services =>
                {
                    services.AddScoped(_ => status);
                    services.AddScoped(_ => Substitute.For<ITacticEditorGameClient>());
                    services.AddScoped(_ => Substitute.For<ITrainingGameClient>());
                    services.AddScoped(_ => Service);
                });
            });

            Client = _factory.CreateClient();
            Client.DefaultRequestHeaders.Add(RequireMcpClientForWrites.HeaderName, RequireMcpClientForWrites.HeaderValue);
        }

        public IContinueGameService Service { get; } = Substitute.For<IContinueGameService>();
        public HttpClient Client { get; }

        public async Task<(HttpStatusCode Status, JsonElement Body)> PostAsync(string url, object body)
        {
            using var response = await Client.PostAsJsonAsync(url, body);
            return (response.StatusCode, JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone());
        }

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await _factory.DisposeAsync();
        }
    }

    [Fact]
    public async Task A_dry_run_answers_with_a_plan_token_and_applying_needs_it()
    {
        await using var rig = new Rig();
        var body = new { until = "next_event" };

        var (status, dry) = await rig.PostAsync("/api/v1/game/continue", body);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("1 Planned", dry.GetProperty("summary").GetString());
        Assert.Equal("None", dry.GetProperty("stoppedBecause").GetString());
        Assert.Equal("2028-07-20", dry.GetProperty("before").GetProperty("nextMatch").GetString());
        var token = dry.GetProperty("planToken").GetString()!;

        var (noToken, problem) = await rig.PostAsync("/api/v1/game/continue?apply=true", body);
        Assert.Equal(HttpStatusCode.BadRequest, noToken);
        Assert.Contains("planToken", problem.GetRawText());
        await rig.Service.DidNotReceive().ContinueAsync(Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<int?>(), true, Arg.Any<CancellationToken>(), Arg.Any<Func<string, bool>?>());

        var (applied, done) = await rig.PostAsync($"/api/v1/game/continue?apply=true&planToken={Uri.EscapeDataString(token)}", body);
        Assert.Equal(HttpStatusCode.OK, applied);
        Assert.Equal("3 Done", done.GetProperty("summary").GetString());
        Assert.Equal("NewMessage", done.GetProperty("stoppedBecause").GetString());
        Assert.Equal(3, done.GetProperty("presses").GetInt32());
        Assert.False(done.TryGetProperty("planToken", out _));
    }

    [Fact]
    public async Task A_token_does_not_apply_a_different_request()
    {
        await using var rig = new Rig();

        var (_, dry) = await rig.PostAsync("/api/v1/game/continue", new { until = "next_event" });
        var token = dry.GetProperty("planToken").GetString()!;

        var (status, _) = await rig.PostAsync($"/api/v1/game/continue?apply=true&planToken={Uri.EscapeDataString(token)}", new { until = "next_event", maxPresses = 99 });

        Assert.Equal(HttpStatusCode.Conflict, status);
    }

    [Fact]
    public async Task A_dry_run_that_would_not_press_has_no_token()
    {
        await using var rig = new Rig();
        rig.Service.ContinueAsync(default, default, default, default, default, default).ReturnsForAnyArgs(Result.Ok(new ContinueRun
        {
            Until = ContinueUntil.NextEvent,
            MaxPresses = 30,
            StoppedBecause = ContinueStop.MatchDay,
            StopDetail = "match day"
        }));

        var (status, dry) = await rig.PostAsync("/api/v1/game/continue", new { });

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("MatchDay", dry.GetProperty("stoppedBecause").GetString());
        Assert.False(dry.TryGetProperty("planToken", out _));
    }

    [Fact]
    public async Task A_flow_that_changed_since_the_dry_run_is_a_409()
    {
        await using var rig = new Rig();
        var body = new { until = "next_event" };
        var (_, dry) = await rig.PostAsync("/api/v1/game/continue", body);
        var token = dry.GetProperty("planToken").GetString()!;

        rig.Service.ContinueAsync(default, default, default, default, default, default)
            .ReturnsForAnyArgs(Result.Fail<ContinueRun>(new PlanChangedError("The flow changed.")));

        var (status, _) = await rig.PostAsync($"/api/v1/game/continue?apply=true&planToken={Uri.EscapeDataString(token)}", body);

        Assert.Equal(HttpStatusCode.Conflict, status);
    }

    [Fact]
    public async Task Applying_needs_the_token_even_when_the_fork_does_not_require_tokens()
    {
        await using var rig = new Rig(required: false);

        var (status, problem) = await rig.PostAsync("/api/v1/game/continue?apply=true", new { until = "next_event" });

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Contains("planToken", problem.GetRawText());
        await rig.Service.DidNotReceive().ContinueAsync(Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<int?>(), true, Arg.Any<CancellationToken>(), Arg.Any<Func<string, bool>?>());
    }
}
