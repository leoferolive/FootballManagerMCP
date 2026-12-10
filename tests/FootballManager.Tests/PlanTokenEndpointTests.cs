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
/// with nothing written.
/// </summary>
public sealed class PlanTokenEndpointTests
{
    private sealed class Rig : IAsyncDisposable
    {
        private readonly WebApplicationFactory<Program> _factory;

        public Rig(bool required = true)
        {
            Status.ReadAsync(default).ReturnsForAnyArgs(_ => ThrowOnStateRead
                ? throw new InvalidOperationException("an answer that isn't what it should be")
                : Task.FromResult(new GameReadings
                {
                    Date = Date is null ? null : DateOnly.Parse(Date),
                    Save = new SaveStatus { Loaded = true, Name = SaveName, IsInvestigationSave = InvestigationSave },
                    Team = "Real Vilanova"
                }));
            Tactic.GetTacticAsync(default).ReturnsForAnyArgs(_ => Task.FromResult(CurrentTactic));
            Training.GetTrainingAsync(default).ReturnsForAnyArgs(_ => Task.FromResult(CurrentTraining));
            Trials.OfferAsync(default!, default, default, default, default).ReturnsForAnyArgs(call => Answer(call.ArgAt<bool>(3), call.ArgAt<Func<IReadOnlyList<PlannedPlayer>, bool>?>(5)));
            Trials.EndAsync(default!, default, default, default).ReturnsForAnyArgs(call => Answer(call.ArgAt<bool>(2), call.ArgAt<Func<IReadOnlyList<PlannedPlayer>, bool>?>(4)));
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
                    services.AddScoped(_ => SetPieceReads);
                    services.AddScoped(_ => SetPieces);
                    services.AddSingleton<TimeProvider>(Clock);
                });
            });

            Client = _factory.CreateClient();
            Client.DefaultRequestHeaders.Add(RequireMcpClientForWrites.HeaderName, RequireMcpClientForWrites.HeaderValue);
        }

        public string? Date { get; set; } = "2026-10-06";
        public int PlannedPlayers { get; set; } = 2;
        public string SaveName { get; set; } = "Real Vilanova - FM27";
        public bool InvestigationSave { get; set; }

        // What the plan does to each player, and what it would do once applied (when the game moved on since).
        public PlayerMenuAction PlannedAction { get; set; } = PlayerMenuAction.WithdrawOffer;
        public PlayerMenuAction? ApplyAction { get; set; }

        // The ids the plan covers when it is applied, when the squad has moved since the dry run.
        public int ApplyIdOffset { get; set; }

        // The service failing once it applies (the game refusing, say).
        public bool FailApply { get; set; }

        public bool ThrowOnStateRead { get; set; }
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
        public ITacticsGameClient SetPieceReads { get; } = Substitute.For<ITacticsGameClient>();
        public ISetPieceEditingService SetPieces { get; } = Substitute.For<ISetPieceEditingService>();
        public HttpClient Client { get; }

        private Result<TrialChanges> Answer(bool applied, Func<IReadOnlyList<PlannedPlayer>, bool>? planMatches)
        {
            var action = applied ? ApplyAction ?? PlannedAction : PlannedAction;
            var steps = Enumerable.Range(1 + (applied ? ApplyIdOffset : 0), PlannedPlayers).Select(id => new PlannedPlayer(id, action)).ToList();

            if (applied && planMatches is not null && !planMatches(steps))
            {
                return Result.Fail<TrialChanges>(new FootballManager.Application.ResultErrors.PlanChangedError("The players changed."));
            }

            if (applied && FailApply)
            {
                return Result.Fail<TrialChanges>(new FootballManager.Application.ResultErrors.ValidationError("playerIds", ["The game refused."]));
            }

            return Result.Ok(TrialsAnswer(applied, ApplyIdOffset));
        }

        private TrialChanges TrialsAnswer(bool applied, int offset = 0) => new()
        {
            Applied = applied,
            Players = Enumerable.Range(1 + (applied ? offset : 0), PlannedPlayers)
                .Select(id => new PlayerScoutingChange { Applied = applied, PlayerId = id, PlayerName = $"P{id}", Choice = "x", Action = PlannedAction }).ToList()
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
        await rig.Trials.Received(1).OfferAsync(Arg.Any<IReadOnlyList<int>>(), 2, 2, true, Arg.Any<CancellationToken>(), Arg.Any<Func<IReadOnlyList<PlannedPlayer>, bool>?>());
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
        await rig.Trials.Received(1).OfferAsync(Arg.Any<IReadOnlyList<int>>(), Arg.Any<int>(), Arg.Any<int?>(), true, Arg.Any<CancellationToken>(), Arg.Any<Func<IReadOnlyList<PlannedPlayer>, bool>?>());
    }

    [Fact]
    public async Task Applying_without_a_token_is_a_400_that_says_to_run_the_dry_run()
    {
        await using var rig = new Rig();

        var (status, problem) = await rig.PostAsync("/api/v1/trials?apply=true", new { playerIds = new[] { 1 }, weeks = 1, expectedPlayers = 1 });

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Contains("dry run", problem.GetProperty("errors").GetProperty("planToken")[0].GetString());
        await rig.Trials.DidNotReceive().OfferAsync(Arg.Any<IReadOnlyList<int>>(), Arg.Any<int>(), Arg.Any<int?>(), true, Arg.Any<CancellationToken>(), Arg.Any<Func<IReadOnlyList<PlannedPlayer>, bool>?>());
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
        await rig.Trials.DidNotReceive().OfferAsync(Arg.Any<IReadOnlyList<int>>(), Arg.Any<int>(), Arg.Any<int?>(), true, Arg.Any<CancellationToken>(), Arg.Any<Func<IReadOnlyList<PlannedPlayer>, bool>?>());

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
        await rig.Trials.DidNotReceive().OfferAsync(Arg.Any<IReadOnlyList<int>>(), Arg.Any<int>(), Arg.Any<int?>(), true, Arg.Any<CancellationToken>(), Arg.Any<Func<IReadOnlyList<PlannedPlayer>, bool>?>());
    }

    [Fact]
    public async Task Without_the_requirement_an_apply_without_a_token_goes_through_as_before_but_a_bad_token_is_still_refused()
    {
        await using var rig = new Rig(required: false);

        var (status, _) = await rig.PostAsync("/api/v1/trials?apply=true", new { playerIds = new[] { 1, 2 }, weeks = 2, expectedPlayers = 2 });
        Assert.Equal(HttpStatusCode.OK, status);
        await rig.Trials.Received(1).OfferAsync(Arg.Any<IReadOnlyList<int>>(), 2, 2, true, Arg.Any<CancellationToken>(), Arg.Any<Func<IReadOnlyList<PlannedPlayer>, bool>?>());

        var (_, dry) = await rig.PostAsync("/api/v1/trials", new { playerIds = new[] { 1, 2 }, weeks = 2 });
        var (changed, _) = await rig.PostAsync($"/api/v1/trials?apply=true&planToken={Uri.EscapeDataString(TokenOf(dry))}",
            new { playerIds = new[] { 1 }, weeks = 2 });
        Assert.Equal(HttpStatusCode.Conflict, changed);
    }

    [Fact]
    public async Task A_body_count_that_differs_from_the_tokens_is_a_409_before_the_token_is_spent()
    {
        await using var rig = new Rig();
        var (_, dry) = await rig.PostAsync("/api/v1/trials", new { playerIds = new[] { 1, 2 }, weeks = 2 });
        var url = $"/api/v1/trials?apply=true&planToken={Uri.EscapeDataString(TokenOf(dry))}";

        var (status, problem) = await rig.PostAsync(url, new { playerIds = new[] { 1, 2 }, weeks = 2, expectedPlayers = 3 });

        Assert.Equal(HttpStatusCode.Conflict, status);
        Assert.Contains("expectedPlayers (3) differs from the 2", Detail(problem));
        await rig.Trials.DidNotReceive().OfferAsync(Arg.Any<IReadOnlyList<int>>(), Arg.Any<int>(), Arg.Any<int?>(), true, Arg.Any<CancellationToken>(), Arg.Any<Func<IReadOnlyList<PlannedPlayer>, bool>?>());

        // The right count (or none) still applies the plan shown.
        Assert.Equal(HttpStatusCode.OK, (await rig.PostAsync(url, new { playerIds = new[] { 1, 2 }, weeks = 2, expectedPlayers = 2 })).Status);
    }

    [Fact]
    public async Task Another_save_loaded_on_the_same_date_is_a_409()
    {
        await using var rig = new Rig { InvestigationSave = true, SaveName = "Investigation" };
        var (_, dry) = await rig.PostAsync("/api/v1/trials", new { playerIds = new[] { 1, 2 }, weeks = 2 });
        rig.InvestigationSave = false;
        rig.SaveName = "Real Vilanova - FM27";

        var (status, problem) = await rig.PostAsync($"/api/v1/trials?apply=true&planToken={Uri.EscapeDataString(TokenOf(dry))}",
            new { playerIds = new[] { 1, 2 }, weeks = 2 });

        Assert.Equal(HttpStatusCode.Conflict, status);
        Assert.Contains("Another save", Detail(problem));
        await rig.Trials.DidNotReceive().OfferAsync(Arg.Any<IReadOnlyList<int>>(), Arg.Any<int>(), Arg.Any<int?>(), true, Arg.Any<CancellationToken>(), Arg.Any<Func<IReadOnlyList<PlannedPlayer>, bool>?>());
    }

    [Fact]
    public async Task The_same_players_planned_for_another_action_at_apply_are_a_409()
    {
        await using var rig = new Rig();
        var (_, dry) = await rig.PostAsync("/api/v1/trials/end", new { playerIds = new[] { 1, 2 } });

        // A trial offer the dry run would withdraw was accepted since: applying would end a trial instead.
        rig.ApplyAction = PlayerMenuAction.EndTrial;

        var (status, problem) = await rig.PostAsync($"/api/v1/trials/end?apply=true&planToken={Uri.EscapeDataString(TokenOf(dry))}",
            new { playerIds = new[] { 1, 2 } });

        Assert.Equal(HttpStatusCode.Conflict, status);
        Assert.Contains("no longer matches", problem.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Other_players_planned_at_apply_than_in_the_dry_run_are_a_409()
    {
        await using var rig = new Rig();
        var (_, dry) = await rig.PostAsync("/api/v1/trials", new { playerIds = new[] { 1, 2, 3 }, weeks = 2 });
        rig.ApplyIdOffset = 1;

        var (status, problem) = await rig.PostAsync($"/api/v1/trials?apply=true&planToken={Uri.EscapeDataString(TokenOf(dry))}",
            new { playerIds = new[] { 1, 2, 3 }, weeks = 2 });

        Assert.Equal(HttpStatusCode.Conflict, status);
        Assert.Contains("no longer matches", problem.GetProperty("title").GetString());
    }

    [Fact]
    public async Task A_token_is_spent_by_an_apply_that_failed()
    {
        await using var rig = new Rig { FailApply = true };
        var (_, dry) = await rig.PostAsync("/api/v1/trials", new { playerIds = new[] { 1, 2 }, weeks = 2 });
        var url = $"/api/v1/trials?apply=true&planToken={Uri.EscapeDataString(TokenOf(dry))}";

        Assert.Equal(HttpStatusCode.BadRequest, (await rig.PostAsync(url, new { playerIds = new[] { 1, 2 }, weeks = 2 })).Status);

        var (status, problem) = await rig.PostAsync(url, new { playerIds = new[] { 1, 2 }, weeks = 2 });

        Assert.Equal(HttpStatusCode.Conflict, status);
        Assert.Contains("already used (by an apply that ran, even if it failed or was cancelled", Detail(problem));
    }

    [Fact]
    public async Task A_state_read_that_throws_leaves_the_dry_run_without_a_token_and_refuses_the_apply()
    {
        await using var rig = new Rig();
        var (_, dry) = await rig.PostAsync("/api/v1/trials", new { playerIds = new[] { 1, 2 }, weeks = 2 });
        rig.ThrowOnStateRead = true;

        var (status, again) = await rig.PostAsync("/api/v1/trials", new { playerIds = new[] { 1, 2 }, weeks = 2 });
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.False(again.TryGetProperty("planToken", out _));

        var (applyStatus, _) = await rig.PostAsync($"/api/v1/trials?apply=true&planToken={Uri.EscapeDataString(TokenOf(dry))}",
            new { playerIds = new[] { 1, 2 }, weeks = 2 });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, applyStatus);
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
    public async Task Set_set_pieces_is_refused_when_the_takers_changed_after_the_dry_run()
    {
        await using var rig = new Rig();
        var takers = new[] { 1001, 1002 };
        rig.SetPieceReads.GetSetPiecesAsync(Arg.Any<CancellationToken>()).Returns(_ => new FootballManager.Domain.Tactics.SetPieces
        {
            PenaltyTakers = [.. takers.Select(index => new FootballManager.Domain.Tactics.SetPiecePerson(index))]
        });
        rig.SetPieces.SetAsync(Arg.Any<FootballManager.Domain.Tactics.Editing.SetPieceChanges>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(call => Result.Ok(new FootballManager.Domain.Tactics.Editing.SetPieceEdit
            {
                Applied = call.ArgAt<bool>(1),
                Steps = [new FootballManager.Domain.Tactics.Editing.TacticEditStep { Action = "Move penalty taker", Status = call.ArgAt<bool>(1) ? EditStepStatus.Done : EditStepStatus.Planned }]
            }));

        var request = new { penaltyOrder = new[] { 2000000002 } };
        var (dryStatus, dry) = await rig.PostAsync("/api/v1/tactics/set-pieces", request);
        Assert.Equal(HttpStatusCode.OK, dryStatus);
        var url = $"/api/v1/tactics/set-pieces?apply=true&planToken={Uri.EscapeDataString(TokenOf(dry))}";

        takers = [1002, 1001];

        var (status, problem) = await rig.PostAsync(url, request);

        Assert.Equal(HttpStatusCode.Conflict, status);
        Assert.Contains("set pieces", Detail(problem));
        await rig.SetPieces.DidNotReceive().SetAsync(Arg.Any<FootballManager.Domain.Tactics.Editing.SetPieceChanges>(), true, Arg.Any<CancellationToken>());

        takers = [1001, 1002];
        var (applied, body) = await rig.PostAsync(url, request);
        Assert.Equal(HttpStatusCode.OK, applied);
        Assert.Equal("1 Done", body.GetProperty("summary").GetString());
    }

    [Fact]
    public async Task Set_set_pieces_takes_the_explicit_nulls_the_mcp_tool_sends_for_what_it_leaves_out()
    {
        await using var rig = new Rig();
        rig.SetPieceReads.GetSetPiecesAsync(Arg.Any<CancellationToken>()).Returns(_ => new FootballManager.Domain.Tactics.SetPieces());
        FootballManager.Domain.Tactics.Editing.SetPieceChanges? seen = null;
        rig.SetPieces.SetAsync(Arg.Any<FootballManager.Domain.Tactics.Editing.SetPieceChanges>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                seen = call.Arg<FootballManager.Domain.Tactics.Editing.SetPieceChanges>();
                return Result.Ok(new FootballManager.Domain.Tactics.Editing.SetPieceEdit());
            });

        var (status, _) = await rig.PostAsync("/api/v1/tactics/set-pieces",
            new { takers = (object?)null, assistant = (object?)null, penaltyOrder = new[] { 2000000002 }, instructions = (object?)null, moves = (object?)null });

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal([2000000002], seen!.PenaltyOrder);
        Assert.Empty(seen.Takers);
        Assert.Empty(seen.Moves);
    }

    [Fact]
    public async Task Set_set_pieces_with_routine_changes_is_refused_when_the_routine_changed_after_the_dry_run()
    {
        await using var rig = new Rig();
        var instruction = "Attack Near Post";
        rig.SetPieceReads.GetSetPiecesAsync(Arg.Any<CancellationToken>()).Returns(_ => new FootballManager.Domain.Tactics.SetPieces());
        rig.SetPieceReads.GetSetPieceRoutinesAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            [
                new FootballManager.Domain.Tactics.SetPieceRoutines
                {
                    Kind = "corners",
                    Routines =
                    [
                        new FootballManager.Domain.Tactics.SetPieceRoutine
                        {
                            Categories = [new FootballManager.Domain.Tactics.RoutineCategory
                            {
                                Type = 4, Zone = "inTheBox",
                                Spots = [new FootballManager.Domain.Tactics.RoutineSpot { Slot = 0, Instruction = instruction, InstructionId = 5 }]
                            }]
                        }
                    ]
                }
            ]);
        rig.SetPieces.SetAsync(Arg.Any<FootballManager.Domain.Tactics.Editing.SetPieceChanges>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(call => Result.Ok(new FootballManager.Domain.Tactics.Editing.SetPieceEdit
            {
                Applied = call.ArgAt<bool>(1),
                Steps = [new FootballManager.Domain.Tactics.Editing.TacticEditStep { Action = "Spot instruction", Status = call.ArgAt<bool>(1) ? EditStepStatus.Done : EditStepStatus.Planned }]
            }));

        var request = new { instructions = new[] { new { kind = "corners", routine = 0, category = 4, slot = 0, instruction = "Go Forward" } } };
        var (_, dry) = await rig.PostAsync("/api/v1/tactics/set-pieces", request);
        var url = $"/api/v1/tactics/set-pieces?apply=true&planToken={Uri.EscapeDataString(TokenOf(dry))}";

        instruction = "Attack Far Post";

        var (status, problem) = await rig.PostAsync(url, request);

        Assert.Equal(HttpStatusCode.Conflict, status);
        Assert.Contains("set pieces", Detail(problem));
        await rig.SetPieces.DidNotReceive().SetAsync(Arg.Any<FootballManager.Domain.Tactics.Editing.SetPieceChanges>(), true, Arg.Any<CancellationToken>());

        instruction = "Attack Near Post";
        Assert.Equal(HttpStatusCode.OK, (await rig.PostAsync(url, request)).Status);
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
