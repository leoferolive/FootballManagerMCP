using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentResults;
using FootballManager.Api.Extensions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.Services;
using FootballManager.Domain.Scouting;
using FootballManager.Domain.Status;
using FootballManager.Domain.Tactics.Editing;
using FootballManager.Domain.Training;
using FootballManager.Domain.Writes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FootballManager.Tests;

/// <summary>
/// The plan token on the API's write endpoints, over HTTP with the services and the game's clients faked: a dry run
/// returns a token, the apply needs it, and a changed request, date or edited state, an expired or used token is a 409
/// with nothing written. Same collection as the other API host tests (the request gate is static).
/// </summary>
[Collection(GameGateCollection.Name)]
public sealed class PlanTokenEndpointTests
{
    private sealed class Rig : IAsyncDisposable
    {
        private readonly WebApplicationFactory<Program> _factory;

        public Rig(bool required = true)
        {
            Status.ReadAsync(default).ReturnsForAnyArgs(_ => Task.FromResult(new GameReadings { Date = Date is null ? null : DateOnly.Parse(Date) }));
            Tactic.GetTacticAsync(default).ReturnsForAnyArgs(_ => Task.FromResult(CurrentTactic));
            Training.GetTrainingAsync(default).ReturnsForAnyArgs(_ => Task.FromResult(CurrentTraining));
            Trials.OfferAsync(default!, default, default, default, default).ReturnsForAnyArgs(call => Result.Ok(TrialsAnswer(call.ArgAt<bool>(3))));
            Trials.EndAsync(default!, default, default, default).ReturnsForAnyArgs(call => Result.Ok(TrialsAnswer(call.ArgAt<bool>(2))));
            Tactics.SetTacticAsync(default!, default, default).ReturnsForAnyArgs(call => Result.Ok(new TacticEdit
            {
                Slot = 2,
                Applied = call.ArgAt<bool>(1),
                Steps = [new TacticEditStep { Action = "Style", Status = call.ArgAt<bool>(1) ? EditStepStatus.Done : EditStepStatus.Planned }]
            }));
            TrainingService.SetTrainingAsync(default!, default, default).ReturnsForAnyArgs(call => Result.Ok(new TrainingChanges
            {
                Applied = call.ArgAt<bool>(1),
                Sessions = [new SessionChange { Date = "2026-10-06", Slot = 0, Change = new OptionChange { Sent = true, Done = true } }]
            }));

            _factory = new ApiFactory().WithWebHostBuilder(builder =>
            {
                builder.UseSetting("PlanTokens:Required", required ? "true" : "false");
                builder.ConfigureTestServices(services =>
                {
                    services.AddScoped(_ => Status);
                    services.AddScoped(_ => Tactic);
                    services.AddScoped(_ => Training);
                    services.AddScoped(_ => Trials);
                    services.AddScoped(_ => Tactics);
                    services.AddScoped(_ => TrainingService);
                    services.AddSingleton<TimeProvider>(Clock);
                });
            });

            Client = _factory.CreateClient();
            Client.DefaultRequestHeaders.Add(RequireMcpClientForWrites.HeaderName, RequireMcpClientForWrites.HeaderValue);
        }

        public string? Date { get; set; } = "2026-10-06";
        public int PlannedPlayers { get; set; } = 2;
        public EditableTactic CurrentTactic { get; set; } = new() { ActiveSlot = 2, Slots = [1, 2, 3], Style = "BlankSlate" };
        public TrainingOverview CurrentTraining { get; set; } = new()
        {
            Players = [new PlayerTraining { PlayerId = 7, Rating = 6.5, Intensity = new TrainingOption { Id = 1, Name = "Normal" } }]
        };

        public FakeTimeProvider Clock { get; } = new();
        public IStatusGameClient Status { get; } = Substitute.For<IStatusGameClient>();
        public ITacticEditorGameClient Tactic { get; } = Substitute.For<ITacticEditorGameClient>();
        public ITrainingGameClient Training { get; } = Substitute.For<ITrainingGameClient>();
        public ITrialsService Trials { get; } = Substitute.For<ITrialsService>();
        public ITacticEditingService Tactics { get; } = Substitute.For<ITacticEditingService>();
        public ITrainingService TrainingService { get; } = Substitute.For<ITrainingService>();
        public HttpClient Client { get; }

        private TrialChanges TrialsAnswer(bool applied) => new()
        {
            Applied = applied,
            Players = Enumerable.Range(1, PlannedPlayers)
                .Select(id => new PlayerScoutingChange { Applied = applied, PlayerId = id, PlayerName = $"P{id}", Choice = "x" }).ToList()
        };

        public async Task<(HttpStatusCode Status, JsonElement Body)> PostAsync(string url, object body)
        {
            using var response = await Client.PostAsJsonAsync(url, body);
            var text = await response.Content.ReadAsStringAsync();
            return (response.StatusCode, JsonDocument.Parse(text).RootElement.Clone());
        }

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await _factory.DisposeAsync();
        }
    }

    private static string TokenOf(JsonElement body) => body.GetProperty("planToken").GetString()!;

    private static string Detail(JsonElement problem) => problem.GetProperty("detail").GetString()!;

    [Fact]
    public async Task A_dry_run_returns_a_token_and_the_apply_takes_the_count_from_it()
    {
        await using var rig = new Rig();
        var (dryStatus, dry) = await rig.PostAsync("/api/v1/trials", new { playerIds = new[] { 1, 2 }, weeks = 2 });

        Assert.Equal(HttpStatusCode.OK, dryStatus);
        Assert.Equal("summary", dry.EnumerateObject().First().Name);
        Assert.True(dry.TryGetProperty("planTokenExpiresAt", out _));

        var (status, applied) = await rig.PostAsync($"/api/v1/trials?apply=true&planToken={Uri.EscapeDataString(TokenOf(dry))}",
            new { playerIds = new[] { 1, 2 }, weeks = 2 });

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.False(applied.TryGetProperty("planToken", out _));
        await rig.Trials.Received(1).OfferAsync(Arg.Any<IReadOnlyList<int>>(), 2, 2, true, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_token_applies_once()
    {
        await using var rig = new Rig();
        var (_, dry) = await rig.PostAsync("/api/v1/trials", new { playerIds = new[] { 1, 2 }, weeks = 2 });
        var url = $"/api/v1/trials?apply=true&planToken={Uri.EscapeDataString(TokenOf(dry))}";

        Assert.Equal(HttpStatusCode.OK, (await rig.PostAsync(url, new { playerIds = new[] { 1, 2 }, weeks = 2 })).Status);

        var (status, problem) = await rig.PostAsync(url, new { playerIds = new[] { 1, 2 }, weeks = 2 });

        Assert.Equal(HttpStatusCode.Conflict, status);
        Assert.Contains("already used", Detail(problem));
        await rig.Trials.Received(1).OfferAsync(Arg.Any<IReadOnlyList<int>>(), Arg.Any<int>(), Arg.Any<int?>(), true, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Applying_without_a_token_is_a_400_that_says_to_run_the_dry_run()
    {
        await using var rig = new Rig();

        var (status, problem) = await rig.PostAsync("/api/v1/trials?apply=true", new { playerIds = new[] { 1 }, weeks = 1, expectedPlayers = 1 });

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Contains("dry run", problem.GetProperty("errors").GetProperty("planToken")[0].GetString());
        await rig.Trials.DidNotReceive().OfferAsync(Arg.Any<IReadOnlyList<int>>(), Arg.Any<int>(), Arg.Any<int?>(), true, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_garbled_token_is_a_400()
    {
        await using var rig = new Rig();

        var (status, problem) = await rig.PostAsync("/api/v1/trials?apply=true&planToken=garbage", new { playerIds = new[] { 1 }, weeks = 1 });

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Contains("planToken", problem.GetProperty("errors").EnumerateObject().Single().Name);
    }

    [Fact]
    public async Task A_changed_request_is_a_409_and_the_token_still_applies_to_the_request_shown()
    {
        await using var rig = new Rig();
        var (_, dry) = await rig.PostAsync("/api/v1/trials", new { playerIds = new[] { 1, 2 }, weeks = 2 });
        var url = $"/api/v1/trials?apply=true&planToken={Uri.EscapeDataString(TokenOf(dry))}";

        var (status, problem) = await rig.PostAsync(url, new { playerIds = new[] { 1, 2, 3 }, weeks = 2 });

        Assert.Equal(HttpStatusCode.Conflict, status);
        Assert.Contains("request differs", Detail(problem));
        await rig.Trials.DidNotReceive().OfferAsync(Arg.Any<IReadOnlyList<int>>(), Arg.Any<int>(), Arg.Any<int?>(), true, Arg.Any<CancellationToken>());

        Assert.Equal(HttpStatusCode.OK, (await rig.PostAsync(url, new { playerIds = new[] { 1, 2 }, weeks = 2 })).Status);
    }

    [Fact]
    public async Task A_new_game_date_is_a_409()
    {
        await using var rig = new Rig();
        var (_, dry) = await rig.PostAsync("/api/v1/trials", new { playerIds = new[] { 1, 2 }, weeks = 2 });
        rig.Date = "2026-10-07";

        var (status, problem) = await rig.PostAsync($"/api/v1/trials?apply=true&planToken={Uri.EscapeDataString(TokenOf(dry))}",
            new { playerIds = new[] { 1, 2 }, weeks = 2 });

        Assert.Equal(HttpStatusCode.Conflict, status);
        Assert.Contains("date changed", Detail(problem));
    }

    [Fact]
    public async Task An_expired_token_is_a_409()
    {
        await using var rig = new Rig();
        var (_, dry) = await rig.PostAsync("/api/v1/trials", new { playerIds = new[] { 1, 2 }, weeks = 2 });
        rig.Clock.Advance(TimeSpan.FromMinutes(11));

        var (status, problem) = await rig.PostAsync($"/api/v1/trials?apply=true&planToken={Uri.EscapeDataString(TokenOf(dry))}",
            new { playerIds = new[] { 1, 2 }, weeks = 2 });

        Assert.Equal(HttpStatusCode.Conflict, status);
        Assert.Contains("expired", Detail(problem));
    }

    [Fact]
    public async Task A_token_does_not_apply_to_another_tool()
    {
        await using var rig = new Rig();
        var (_, dry) = await rig.PostAsync("/api/v1/trials", new { playerIds = new[] { 1, 2 }, weeks = 2 });

        var (status, problem) = await rig.PostAsync($"/api/v1/trials/end?apply=true&planToken={Uri.EscapeDataString(TokenOf(dry))}",
            new { playerIds = new[] { 1, 2 } });

        Assert.Equal(HttpStatusCode.Conflict, status);
        Assert.Contains("another tool", Detail(problem));
    }

    [Fact]
    public async Task A_plan_with_nothing_to_apply_gets_no_token()
    {
        await using var rig = new Rig { PlannedPlayers = 0 };
        var (_, dry) = await rig.PostAsync("/api/v1/trials", new { playerIds = new[] { 1 }, weeks = 2 });

        Assert.False(dry.TryGetProperty("planToken", out _));
    }

    [Fact]
    public async Task A_dry_run_without_the_game_date_gets_no_token()
    {
        await using var rig = new Rig { Date = null };
        var (status, dry) = await rig.PostAsync("/api/v1/trials", new { playerIds = new[] { 1, 2 }, weeks = 2 });

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.False(dry.TryGetProperty("planToken", out _));
    }

    [Fact]
    public async Task An_apply_that_cannot_read_the_game_is_a_503_and_writes_nothing()
    {
        await using var rig = new Rig();
        var (_, dry) = await rig.PostAsync("/api/v1/trials", new { playerIds = new[] { 1, 2 }, weeks = 2 });
        rig.Date = null;

        var (status, _) = await rig.PostAsync($"/api/v1/trials?apply=true&planToken={Uri.EscapeDataString(TokenOf(dry))}",
            new { playerIds = new[] { 1, 2 }, weeks = 2 });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, status);
        await rig.Trials.DidNotReceive().OfferAsync(Arg.Any<IReadOnlyList<int>>(), Arg.Any<int>(), Arg.Any<int?>(), true, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Without_the_requirement_an_apply_without_a_token_goes_through_as_before_but_a_bad_token_is_still_refused()
    {
        await using var rig = new Rig(required: false);

        var (status, _) = await rig.PostAsync("/api/v1/trials?apply=true", new { playerIds = new[] { 1, 2 }, weeks = 2, expectedPlayers = 2 });
        Assert.Equal(HttpStatusCode.OK, status);
        await rig.Trials.Received(1).OfferAsync(Arg.Any<IReadOnlyList<int>>(), 2, 2, true, Arg.Any<CancellationToken>());

        var (_, dry) = await rig.PostAsync("/api/v1/trials", new { playerIds = new[] { 1, 2 }, weeks = 2 });
        var (changed, _) = await rig.PostAsync($"/api/v1/trials?apply=true&planToken={Uri.EscapeDataString(TokenOf(dry))}",
            new { playerIds = new[] { 1 }, weeks = 2 });
        Assert.Equal(HttpStatusCode.Conflict, changed);
    }

    [Fact]
    public async Task Set_tactic_is_refused_when_the_tactic_was_edited_after_the_dry_run()
    {
        await using var rig = new Rig();
        var (_, dry) = await rig.PostAsync("/api/v1/tactics", new { slot = 2, style = "Gegenpress" });
        var url = $"/api/v1/tactics?apply=true&planToken={Uri.EscapeDataString(TokenOf(dry))}";

        rig.CurrentTactic = new EditableTactic { ActiveSlot = 2, Slots = [1, 2, 3], Style = "Possession" };

        var (status, problem) = await rig.PostAsync(url, new { slot = 2, style = "Gegenpress" });

        Assert.Equal(HttpStatusCode.Conflict, status);
        Assert.Contains("tactic", Detail(problem));
        await rig.Tactics.DidNotReceive().SetTacticAsync(Arg.Any<TacticChanges>(), true, Arg.Any<CancellationToken>());

        // Back as it was, the same token applies.
        rig.CurrentTactic = new EditableTactic { ActiveSlot = 2, Slots = [1, 2, 3], Style = "BlankSlate" };
        Assert.Equal(HttpStatusCode.OK, (await rig.PostAsync(url, new { slot = 2, style = "Gegenpress" })).Status);
    }

    [Fact]
    public async Task Set_training_notices_a_players_changed_intensity_but_not_a_new_rating()
    {
        await using var rig = new Rig();
        var request = new { players = new[] { new { playerId = 7, intensity = 2 } } };
        var (_, dry) = await rig.PostAsync("/api/v1/training", request);
        var url = $"/api/v1/training?apply=true&planToken={Uri.EscapeDataString(TokenOf(dry))}";

        rig.CurrentTraining = new TrainingOverview
        {
            Players = [new PlayerTraining { PlayerId = 7, Rating = 7.1, Intensity = new TrainingOption { Id = 1, Name = "Normal" } }]
        };
        Assert.Equal(HttpStatusCode.OK, (await rig.PostAsync(url, request)).Status);

        var (_, second) = await rig.PostAsync("/api/v1/training", request);
        rig.CurrentTraining = new TrainingOverview
        {
            Players = [new PlayerTraining { PlayerId = 7, Intensity = new TrainingOption { Id = 2, Name = "Double" } }]
        };

        var (status, problem) = await rig.PostAsync($"/api/v1/training?apply=true&planToken={Uri.EscapeDataString(TokenOf(second))}", request);
        Assert.Equal(HttpStatusCode.Conflict, status);
        Assert.Contains("training", Detail(problem));
    }
}
