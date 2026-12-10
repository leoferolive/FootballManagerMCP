using NSubstitute;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Services;
using FootballManager.Application.ResultErrors;
using FootballManager.Domain.Tactics;
using FootballManager.Domain.Tactics.Editing;
using FootballManager.Domain.Writes;

namespace FootballManager.Tests;

public class SetPieceEditingServiceTests : IDisposable
{
    private string? PluginVersion { get; set; } = "0.15.0";

    private static long Id(int n) => FakeSetPieceGame.IdBase + n;

    private readonly FakeSetPieceGame _game = new();
    private readonly FootballManager.Application.Interfaces.IStatusGameClient _status = NSubstitute.Substitute.For<FootballManager.Application.Interfaces.IStatusGameClient>();
    private readonly SetPieceEditingService _service;

    public SetPieceEditingServiceTests()
    {
        SetPieceEditingService.SettlePoll = TimeSpan.Zero;
        _status.ReadAsync(Arg.Any<CancellationToken>()).Returns(_ => new FootballManager.Domain.Status.GameReadings
        {
            Plugin = new FootballManager.Domain.Status.PluginStatus { Reachable = true, Version = PluginVersion }
        });
        _service = new SetPieceEditingService(_game, _game, _status);
    }

    public void Dispose()
    {
        SetPieceEditingService.SettlePoll = TimeSpan.FromMilliseconds(300);
    }

    private static TakerListChange List(string kind, string foot, params int[] players) =>
        new() { Kind = kind, Foot = foot, Players = [.. players.Select(n => (int)Id(n))] };

    private async Task<SetPieceEdit> Run(SetPieceChanges changes, bool apply)
    {
        var result = await _service.SetAsync(changes, apply);
        Assert.True(result.IsSuccess, string.Join("; ", result.Errors.Select(error => error.Message)));
        return result.Value;
    }

    [Fact]
    public async Task A_dry_run_plans_removals_then_the_add_then_the_moves_and_writes_nothing()
    {
        // Left corners are 11, 12, 13: wanted 13, 15, 11 (12 out, 15 in, 13 up front).
        var edit = await Run(new SetPieceChanges { Takers = [List(SetPieceKinds.Corners, "left", 13, 15, 11)] }, apply: false);

        Assert.Empty(_game.Writes);
        Assert.False(edit.Applied);
        Assert.Equal(["Add takers", "Remove taker", "Move taker", "Move taker"], edit.Steps.Select(step => step.Action));
        Assert.All(edit.Steps, step => Assert.Equal(EditStepStatus.Planned, step.Status));
        Assert.Equal("place 2", edit.Steps[1].From);
        Assert.Contains(edit.Notes, note => note.Contains("end of the list", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Applying_a_taker_list_leaves_the_game_with_exactly_that_list_and_each_step_read_back()
    {
        var edit = await Run(new SetPieceChanges { Takers = [List(SetPieceKinds.Corners, "left", 13, 15, 11)] }, apply: true);

        Assert.Equal([1013, 1015, 1011], _game.Takers[(SetPieceKinds.Corners, "left")]);
        Assert.All(edit.Steps, step => Assert.Equal(EditStepStatus.Done, step.Status));
        Assert.Equal("4 Done", edit.Summary);
        Assert.Equal(["add corners left 1015", "remove corners left 1", "move corners left 1>0", "move corners left 2>1"], _game.Writes);
    }

    [Fact]
    public async Task A_list_that_is_already_right_has_no_steps()
    {
        var edit = await Run(new SetPieceChanges { Takers = [List(SetPieceKinds.Corners, "right", 14, 11)] }, apply: true);

        Assert.Empty(edit.Steps);
        Assert.Empty(_game.Writes);
    }

    [Fact]
    public async Task An_empty_list_is_built_by_one_add_and_the_two_feet_are_independent()
    {
        var edit = await Run(new SetPieceChanges { Takers = [List(SetPieceKinds.FreeKickDirect, "left", 12, 14)] }, apply: true);

        Assert.Equal(["Add takers"], edit.Steps.Select(step => step.Action));
        Assert.Equal([1012, 1014], _game.Takers[(SetPieceKinds.FreeKickDirect, "left")]);
        Assert.Equal([1015], _game.Takers[(SetPieceKinds.FreeKickDirect, "right")]);
    }

    [Fact]
    public async Task An_add_the_game_cant_take_is_refused_in_the_plan_and_the_list_is_left_untouched()
    {
        _game.NoReferenceForAdds = true;

        foreach (var apply in new[] { false, true })
        {
            var result = await _service.SetAsync(new SetPieceChanges { Takers = [List(SetPieceKinds.Corners, "left", 13, 15, 11)] }, apply);

            Assert.True(result.IsFailed);
            Assert.Contains("can't take new players", Messages(result));
        }

        Assert.Empty(_game.Writes);
        Assert.Equal([1011, 1012, 1013], _game.Takers[(SetPieceKinds.Corners, "left")]);
    }

    [Fact]
    public async Task An_add_the_game_ignores_leaves_the_removals_unsent_and_the_list_as_it_was()
    {
        _game.IgnoreWrites = true;

        var edit = await Run(new SetPieceChanges { Takers = [List(SetPieceKinds.Corners, "left", 13, 15, 11)] }, apply: true);

        Assert.Equal([EditStepStatus.Failed], edit.Steps.Select(step => step.Status));
        Assert.Equal(["add corners left 1015"], _game.Writes);
        Assert.Equal([1011, 1012, 1013], _game.Takers[(SetPieceKinds.Corners, "left")]);
    }

    [Theory]
    [InlineData("0.14.0")]
    [InlineData(null)]
    [InlineData("nonsense")]
    public async Task A_plan_with_an_add_is_refused_when_the_plugin_is_older_but_one_without_is_not(string? version)
    {
        PluginVersion = version;

        var withAdd = await _service.SetAsync(new SetPieceChanges { Takers = [List(SetPieceKinds.Corners, "left", 11, 12, 13, 15)] }, apply: false);
        Assert.True(withAdd.IsFailed);
        Assert.Contains("plugin 0.15.0", Messages(withAdd));
        Assert.Contains("Nothing was changed", Messages(withAdd));

        var reorder = await _service.SetAsync(new SetPieceChanges { Takers = [List(SetPieceKinds.Corners, "left", 13, 12, 11)] }, apply: false);
        Assert.True(reorder.IsSuccess);
    }

    [Fact]
    public async Task A_game_that_didnt_say_who_is_responsible_is_refused_like_a_delegation()
    {
        _game.ResponsibilityUnknown = true;

        var result = await _service.SetAsync(new SetPieceChanges { PenaltyOrder = [(int)Id(12)] }, apply: true);

        Assert.True(result.IsFailed);
        Assert.Contains("Couldn't confirm who is responsible", Messages(result));
        Assert.Empty(_game.Writes);
    }

    [Fact]
    public async Task A_game_that_ignores_a_write_shows_it_as_failed_and_the_rest_is_skipped()
    {
        _game.IgnoreWrites = true;

        var edit = await Run(new SetPieceChanges { Takers = [List(SetPieceKinds.Corners, "left", 13, 11, 12)] }, apply: true);

        Assert.Equal([EditStepStatus.Failed], edit.Steps.Select(step => step.Status));
        Assert.Contains("holds", edit.Steps[0].Detail);
        Assert.Contains(edit.Notes, note => note.Contains("not tried", StringComparison.Ordinal));
        Assert.Single(_game.Writes);
    }

    [Fact]
    public async Task A_refusal_by_the_game_is_a_failed_step_and_stops_the_run()
    {
        _game.RejectWith = new GameRejectedException("The game refused.");

        var edit = await Run(new SetPieceChanges { PenaltyOrder = [(int)Id(14)], Takers = [List(SetPieceKinds.Corners, "right", 14)] }, apply: true);

        Assert.Equal(EditStepStatus.Failed, edit.Steps[0].Status);
        Assert.Equal("The game refused.", edit.Steps[0].Detail);
        Assert.Equal(1, edit.Counts.Failed);
    }

    [Fact]
    public async Task A_game_that_stops_answering_leaves_the_step_unknown()
    {
        _game.RejectWith = new GameUnavailableException("gone");

        var edit = await Run(new SetPieceChanges { Takers = [List(SetPieceKinds.Corners, "right", 14)] }, apply: true);

        Assert.Equal(EditStepStatus.Unknown, edit.Steps[0].Status);
    }

    [Fact]
    public async Task The_penalty_order_moves_the_named_players_to_the_front_in_that_order()
    {
        var edit = await Run(new SetPieceChanges { PenaltyOrder = [(int)Id(14), (int)Id(12)] }, apply: true);

        Assert.Equal([1014, 1012, 1011, 1013], _game.Penalties);
        Assert.Equal(2, edit.Counts.Done);
        Assert.Equal(["penalty 3>0", "penalty 2>1"], _game.Writes);
    }

    [Fact]
    public async Task A_penalty_taker_the_game_doesnt_list_is_refused_with_nothing_written()
    {
        var result = await _service.SetAsync(new SetPieceChanges { PenaltyOrder = [(int)Id(16)] }, apply: true);

        Assert.True(result.IsFailed);
        Assert.Contains("penalty list", Messages(result));
        Assert.Empty(_game.Writes);
    }

    [Fact]
    public async Task A_player_outside_the_squad_is_refused()
    {
        var result = await _service.SetAsync(new SetPieceChanges { Takers = [new TakerListChange { Kind = SetPieceKinds.Corners, Foot = "left", Players = [123] }] }, apply: false);

        Assert.True(result.IsFailed);
        Assert.Contains("123", Messages(result));
    }

    private static string Messages(FluentResults.ResultBase result) =>
        string.Join(" | ", result.Errors.OfType<ValidationError>().SelectMany(error => error.ErrorMessages));

    [Theory]
    [InlineData(true, false, false)]
    public async Task Delegated_takers_refuse_taker_penalty_and_assistant_writes_naming_who_has_them(bool takers, bool tactic, bool personnel)
    {
        _game.TakersDelegated = takers;
        _game.TacticDelegated = tactic;
        _game.PersonnelDelegated = personnel;

        foreach (var changes in new[]
                 {
                     new SetPieceChanges { Takers = [List(SetPieceKinds.Corners, "right", 14)] },
                     new SetPieceChanges { PenaltyOrder = [(int)Id(12)] },
                     new SetPieceChanges { Assistant = [new AssistantChange { Kind = SetPieceKinds.Corners, Feet = "both" }] }
                 })
        {
            var result = await _service.SetAsync(changes, apply: true);

            Assert.True(result.IsFailed);
            Assert.Contains("Assistant Coach", Messages(result));
            Assert.Contains("take the responsibility back", Messages(result));
        }

        Assert.Empty(_game.Writes);
    }

    [Fact]
    public async Task Delegated_takers_dont_stop_routine_writes_but_a_delegated_tactic_or_personnel_does()
    {
        _game.TakersDelegated = true;
        var instruction = new InstructionChange { Kind = SetPieceKinds.Corners, Routine = 0, Category = 4, Slot = 1, Instruction = "Go Forward" };

        Assert.True((await _service.SetAsync(new SetPieceChanges { Instructions = [instruction] }, apply: true)).IsSuccess);

        _game.TacticDelegated = true;
        Assert.True((await _service.SetAsync(new SetPieceChanges { Instructions = [instruction] }, apply: true)).IsFailed);

        _game.TacticDelegated = false;
        _game.PersonnelDelegated = true;
        Assert.True((await _service.SetAsync(new SetPieceChanges { Moves = [new SpotMove { Kind = SetPieceKinds.Corners, FromCategory = 4, FromSlot = 1, ToCategory = 7, ToSlot = 0 }] }, apply: true)).IsFailed);
    }

    [Fact]
    public async Task The_assistant_is_asked_and_the_step_is_done_once_the_lists_changed()
    {
        var edit = await Run(new SetPieceChanges { Assistant = [new AssistantChange { Kind = SetPieceKinds.Corners, Feet = "both" }] }, apply: true);

        Assert.Equal(EditStepStatus.Done, edit.Steps[0].Status);
        Assert.Equal([1015, 1016], _game.Takers[(SetPieceKinds.Corners, "left")]);
        Assert.Contains(edit.Notes, note => note.Contains("assistant", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task An_assistant_whose_pick_changes_nothing_is_done_with_a_detail_and_doesnt_stop_the_run()
    {
        _game.AssistantPicks = [1011, 1012, 1013];

        var edit = await Run(new SetPieceChanges
        {
            Assistant = [new AssistantChange { Kind = SetPieceKinds.Corners, Feet = "left" }],
            PenaltyOrder = [(int)Id(12)]
        }, apply: true);

        Assert.Equal(EditStepStatus.Done, edit.Steps[0].Status);
        Assert.Contains("Sent", edit.Steps[0].Detail);
        Assert.Equal(EditStepStatus.Done, edit.Steps[1].Status);
    }

    [Fact]
    public async Task The_assistant_and_a_list_of_the_same_kind_cant_be_planned_together()
    {
        var result = await _service.SetAsync(new SetPieceChanges
        {
            Assistant = [new AssistantChange { Kind = SetPieceKinds.Corners, Feet = "left" }],
            Takers = [List(SetPieceKinds.Corners, "right", 14)]
        }, apply: false);

        Assert.True(result.IsFailed);
        Assert.Contains("second call", Messages(result));
    }

    [Fact]
    public async Task A_kind_the_game_sent_no_takers_for_is_refused()
    {
        var result = await _service.SetAsync(new SetPieceChanges { Takers = [List(SetPieceKinds.FreeKickWide, "left", 11)] }, apply: false);

        Assert.True(result.IsFailed);
        Assert.Contains("didn't send", Messages(result));
    }

    [Theory]
    [InlineData("sideways", "left")]
    [InlineData("corners", "centre")]
    public async Task An_unknown_kind_or_foot_is_refused(string kind, string foot)
    {
        var result = await _service.SetAsync(new SetPieceChanges { Takers = [new TakerListChange { Kind = kind, Foot = foot }] }, apply: false);

        Assert.True(result.IsFailed);
    }

    [Fact]
    public async Task Nothing_to_change_is_refused()
    {
        Assert.True((await _service.SetAsync(new SetPieceChanges(), apply: false)).IsFailed);
    }

    [Fact]
    public async Task A_routine_spots_instruction_is_set_by_label_and_read_back()
    {
        var edit = await Run(new SetPieceChanges
        {
            Instructions = [new InstructionChange { Kind = SetPieceKinds.Corners, Routine = 0, Category = 4, Slot = 1, Instruction = "go forward" }]
        }, apply: true);

        Assert.Equal(EditStepStatus.Done, edit.Steps[0].Status);
        Assert.Equal("Attack Far Post", edit.Steps[0].From);
        Assert.Equal("Go Forward", edit.Steps[0].To);
        Assert.Equal("Go Forward", _game.Routines[0].Routines[0].Categories[0].Spots[1].Instruction);
    }

    [Fact]
    public async Task A_spot_that_already_has_the_instruction_is_left_alone_with_a_note()
    {
        var edit = await Run(new SetPieceChanges
        {
            Instructions = [new InstructionChange { Kind = SetPieceKinds.Corners, Routine = 0, Category = 4, Slot = 0, Instruction = "Attack Near Post" }]
        }, apply: true);

        Assert.Empty(edit.Steps);
        Assert.Contains(edit.Notes, note => note.Contains("already has", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(0, 4, 1, "Mark Keeper", "doesn't offer")]
    [InlineData(0, 4, 1, "Nonsense", "It offers")]
    [InlineData(0, 4, 9, "Go Forward", "no spot 9")]
    [InlineData(0, 99, 0, "Go Forward", "no category 99")]
    [InlineData(5, 4, 0, "Go Forward", "no corners routine 5")]
    public async Task An_instruction_the_spot_doesnt_offer_or_a_spot_that_isnt_there_is_refused_with_the_reason(
        int routine, int category, int slot, string instruction, string reason)
    {
        var result = await _service.SetAsync(new SetPieceChanges
        {
            Instructions = [new InstructionChange { Kind = SetPieceKinds.Corners, Routine = routine, Category = category, Slot = slot, Instruction = instruction }]
        }, apply: true);

        Assert.True(result.IsFailed);
        Assert.Contains(reason, Messages(result));
        Assert.Empty(_game.Writes);
    }

    [Fact]
    public async Task A_spot_move_is_verified_by_the_two_categories_sizes_and_notes_that_the_game_picks_the_rank()
    {
        var edit = await Run(new SetPieceChanges
        {
            Moves = [new SpotMove { Kind = SetPieceKinds.Corners, Routine = 0, FromCategory = 4, FromSlot = 1, ToCategory = 7, ToSlot = 0 }]
        }, apply: true);

        Assert.Equal(EditStepStatus.Done, edit.Steps[0].Status);
        Assert.Equal(2, _game.Routines[0].Routines[0].Categories[1].Spots.Count);
        Assert.Contains(edit.Notes, note => note.Contains("picks where", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_move_the_game_ignores_is_failed()
    {
        _game.IgnoreWrites = true;

        var edit = await Run(new SetPieceChanges
        {
            Moves = [new SpotMove { Kind = SetPieceKinds.Corners, Routine = 0, FromCategory = 4, FromSlot = 1, ToCategory = 7, ToSlot = 0 }]
        }, apply: true);

        Assert.Equal(EditStepStatus.Failed, edit.Steps[0].Status);
    }

    [Fact]
    public async Task Two_moves_of_one_routine_in_a_call_are_refused()
    {
        var move = new SpotMove { Kind = SetPieceKinds.Corners, Routine = 0, FromCategory = 4, FromSlot = 1, ToCategory = 7, ToSlot = 0 };

        Assert.True((await _service.SetAsync(new SetPieceChanges { Moves = [move, move] }, apply: false)).IsFailed);
    }

    [Fact]
    public async Task A_game_that_cant_be_read_is_unavailable()
    {
        _game.ReadsFailWith = new GameUnavailableException("no game");

        var result = await _service.SetAsync(new SetPieceChanges { PenaltyOrder = [(int)Id(12)] }, apply: false);

        Assert.True(result.IsFailed);
        Assert.IsType<GameUnavailableError>(result.Errors[0]);
    }

    [Fact]
    public async Task A_cancelled_apply_before_any_write_cancels_and_after_one_reports_what_was_done()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => _service.SetAsync(
            new SetPieceChanges { PenaltyOrder = [(int)Id(14)] }, apply: true, cancelled.Token));

        Assert.Empty(_game.Writes);
    }
}
