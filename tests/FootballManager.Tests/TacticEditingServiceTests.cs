using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Application.Services;
using FootballManager.Domain.Tactics;
using FootballManager.Domain.Tactics.Editing;

namespace FootballManager.Tests;

// SetTacticAsync against a game that behaves like the tactics screen: writes change what it holds, and what it holds is
// what the service reads back between stages.
public class TacticEditingServiceTests
{
    private readonly FakeTacticGame _game = new();
    private readonly TacticEditingService _editing;

    public TacticEditingServiceTests()
    {
        _editing = new TacticEditingService(_game);
    }

    private static TacticChanges Changes(Action<TacticChanges>? set = null)
    {
        var changes = new TacticChanges { Slot = 1 };
        set?.Invoke(changes);
        return changes;
    }

    private static LineupChange Player(int id, string? position = null, string? role = null, string? outPosition = null, string? outRole = null)
    {
        return new LineupChange
        {
            PlayerId = id,
            Position = position is null && outPosition is null ? null : new ByPhase<string> { InPossession = position, OutOfPossession = outPosition },
            Role = role is null && outRole is null ? null : new ByPhase<string> { InPossession = role, OutOfPossession = outRole }
        };
    }

    private static string Messages(FluentResults.Result<TacticEdit> result)
    {
        Assert.True(result.IsFailed);
        return string.Join(" | ", result.Errors.OfType<ValidationError>().SelectMany(error => error.ErrorMessages));
    }

    private async Task<TacticEdit> Dry(TacticChanges changes) => (await _editing.SetTacticAsync(changes, apply: false)).Value;

    private async Task<TacticEdit> Apply(TacticChanges changes) => (await _editing.SetTacticAsync(changes, apply: true)).Value;

    // ---- validation: nothing is written for a request the game's own options rule out

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    public async Task A_slot_outside_the_three_is_refused(int slot)
    {
        var result = await _editing.SetTacticAsync(Changes(c => c.Slot = slot), apply: true);

        Assert.Contains("Must be 1 to 3", Messages(result));
        Assert.Empty(_game.Writes);
    }

    [Fact]
    public async Task A_slot_that_holds_no_tactic_is_refused()
    {
        _game.Tactic.Slots = [1, 2];

        Assert.Contains("Slot 3 holds no tactic", Messages(await _editing.SetTacticAsync(Changes(c => c.Slot = 3), apply: true)));
    }

    [Fact]
    public async Task Keys_the_game_does_not_offer_are_refused_and_each_is_named_with_the_valid_ones()
    {
        var result = await _editing.SetTacticAsync(Changes(c =>
        {
            c.Style = "Nonsense";
            c.Mentality = "Reckless";
            c.TeamInstructions["Unknown"] = "Fast";
            c.TeamInstructions["Tempo"] = "Warp";
            c.Formation = new ByPhase<string> { InPossession = "9-9-9", OutOfPossession = "9-9-9" };
        }), apply: true);

        var messages = Messages(result);
        Assert.Contains("Unknown key 'Nonsense'. Use one of: Balanced, Gegenpress", messages);
        Assert.Contains("Unknown key 'Reckless'", messages);
        Assert.Contains("Unknown team instruction. Use one of: Tempo", messages);
        Assert.Contains("Unknown key 'Warp'. Use one of: Slow, Fast", messages);
        Assert.Equal(2, result.Errors.OfType<ValidationError>().Count(e => e.PropertyName.StartsWith("formation.")));
        Assert.Empty(_game.Writes);
    }

    [Fact]
    public async Task A_lineup_of_more_than_eleven_is_refused_without_checking_the_rest()
    {
        var result = await _editing.SetTacticAsync(Changes(c => c.Lineup = [.. Enumerable.Range(1, 12).Select(id => Player(id))]), apply: false);

        Assert.Equal("A lineup has 11 players, not 12.", Messages(result));
    }

    [Fact]
    public async Task Naming_a_player_twice_is_refused()
    {
        var result = await _editing.SetTacticAsync(Changes(c => c.Lineup = [Player(1), Player(1)]), apply: false);

        Assert.Contains("Player 1 is listed 2 times", Messages(result));
    }

    [Fact]
    public async Task A_player_from_outside_the_eleven_needs_all_eleven_to_be_listed()
    {
        var result = await _editing.SetTacticAsync(Changes(c => c.Lineup = [Player(12, "ST", outPosition: "ST")]), apply: false);

        Assert.Contains("Player 12 isn't in the starting eleven: to bring players in, list all 11", Messages(result));
    }

    [Fact]
    public async Task A_player_outside_the_squad_is_refused()
    {
        var result = await _editing.SetTacticAsync(Changes(c => c.Lineup = [Player(999)]), apply: false);

        Assert.Contains("No first-team player has id 999", Messages(result));
    }

    [Fact]
    public async Task A_position_that_is_not_one_of_the_games_is_refused()
    {
        var result = await _editing.SetTacticAsync(Changes(c => c.Lineup = [Player(1, "XX")]), apply: false);

        Assert.Contains("Unknown position 'XX'", Messages(result));
    }

    [Fact]
    public async Task A_newcomer_must_be_given_a_position_in_both_phases()
    {
        var everyone = Enumerable.Range(1, 11).Select(id => Player(id)).ToList();
        everyone[10] = Player(12);

        var result = await _editing.SetTacticAsync(Changes(c => c.Lineup = everyone), apply: false);

        Assert.Contains("Player 12 comes into the eleven: give their position in both phases", Messages(result));
    }

    [Fact]
    public async Task A_role_the_options_do_not_list_is_refused()
    {
        var result = await _editing.SetTacticAsync(Changes(c => c.Lineup = [Player(1, role: "Magician")]), apply: false);

        Assert.Contains("Unknown in possession role 'Magician'", Messages(result));
    }

    [Fact]
    public async Task A_role_the_position_does_not_offer_is_refused_with_the_ones_it_does()
    {
        _game.RolesAt["GK"] = ["Keeper", "SweeperKeeper"];

        var result = await _editing.SetTacticAsync(Changes(c => c.Lineup = [Player(1, role: "Stopper")]), apply: false);

        Assert.Contains("GK has no in possession role 'Stopper'. It offers: Keeper, SweeperKeeper", Messages(result));
    }

    [Fact]
    public async Task A_player_the_game_rates_in_no_role_there_is_named()
    {
        _game.RolesAt["DR"] = [];

        var result = await _editing.SetTacticAsync(Changes(c => c.Lineup = [Player(2, role: "Stopper")]), apply: false);

        Assert.Contains("The game rates player 2 in no in possession role at DR", Messages(result));
    }

    [Fact]
    public async Task A_role_is_checked_at_the_position_asked_for_not_the_current_one()
    {
        _game.RolesAt["ST"] = ["Stopper"];

        var edit = await Dry(Changes(c => c.Lineup = [Player(2, "ST", "Stopper", outPosition: "ST")]));

        Assert.DoesNotContain(edit.Steps, step => step.Status == EditStepStatus.Failed);
    }

    [Fact]
    public async Task Roles_are_not_checked_against_positions_a_formation_change_is_about_to_move()
    {
        var edit = await Dry(Changes(c =>
        {
            c.Formation = new ByPhase<string> { InPossession = "3-4-3" };
            c.Lineup = [Player(1, role: "Keeper")];
        }));

        Assert.Equal(0, _game.RoleCalls);
        Assert.Contains(edit.Steps, step => step.Action == "Lineup");
    }

    [Fact]
    public async Task A_player_instruction_the_game_does_not_list_or_given_twice_in_a_group_is_refused()
    {
        var result = await _editing.SetTacticAsync(Changes(c => c.Lineup = [new LineupChange
        {
            PlayerId = 1,
            Instructions = new ByPhase<List<string>> { InPossession = ["Bogus", "More", "Less"] }
        }]), apply: false);

        var messages = Messages(result);
        Assert.Contains("Unknown in possession player instruction 'Bogus'", messages);
        Assert.Contains("Only one instruction per group: Dribble is given twice", messages);
    }

    [Fact]
    public async Task Two_players_given_the_same_position_and_two_goalkeepers_are_refused()
    {
        var result = await _editing.SetTacticAsync(
            Changes(c => c.Lineup = [Player(2, "DCL", outPosition: "DCL"), Player(3, "DCL", outPosition: "GK"), Player(4, "GK", outPosition: "GK")]),
            apply: false);

        var messages = Messages(result);
        Assert.Contains("2 players are given DCL in possession", messages);
        Assert.Contains("Only one player can be GK out of possession", messages);
    }

    [Fact]
    public async Task A_game_that_is_down_before_anything_is_written_is_reported_as_unavailable()
    {
        _game.FailReads = true;

        var result = await _editing.SetTacticAsync(Changes(), apply: true);

        Assert.IsType<GameUnavailableError>(result.Errors.Single());
        Assert.Empty(_game.Writes);
        Assert.IsType<GameUnavailableError>((await _editing.GetOptionsAsync()).Errors.Single());
    }

    [Fact]
    public async Task The_options_are_passed_through()
    {
        Assert.Same(_game.Options, (await _editing.GetOptionsAsync()).Value);
    }

    // ---- dry runs: what would change, with nothing written

    [Fact]
    public async Task A_dry_run_plans_only_what_differs_from_what_the_game_holds()
    {
        var edit = await Dry(Changes(c =>
        {
            c.Style = "Balanced";
            c.Mentality = "Positive";
            c.TeamInstructions["Tempo"] = "Slow";
            c.Formation = new ByPhase<string> { InPossession = "4-4-2", OutOfPossession = "4-4-2" };
        }));

        var step = Assert.Single(edit.Steps);
        Assert.Equal(("Mentality", "Balanced", "Positive", EditStepStatus.Planned), (step.Action, step.From, step.To, step.Status));
        Assert.False(edit.Applied);
        Assert.Empty(_game.Writes);
    }

    [Fact]
    public async Task A_dry_run_lists_changes_in_the_games_order()
    {
        var edit = await Dry(Changes(c =>
        {
            c.Formation = new ByPhase<string> { InPossession = "3-4-3", OutOfPossession = "5-3-2" };
            c.TeamInstructions["Tempo"] = "Fast";
            c.Mentality = "Positive";
            c.Style = "Gegenpress";
        }));

        Assert.Equal(["Style", "Mentality", "Team instruction", "Formation", "Formation"], edit.Steps.Select(s => s.Action));
        Assert.Equal(["in possession", "out of possession"], edit.Steps.Where(s => s.Action == "Formation").Select(s => s.Subject));
        Assert.Contains(edit.Notes, n => n.Contains("A new style resets the mentality"));
        Assert.Contains(edit.Notes, n => n.Contains("A formation change makes the game redo the lineup"));
    }

    [Fact]
    public async Task A_dry_run_of_another_slot_plans_every_setting_without_knowing_what_it_holds()
    {
        var edit = await Dry(Changes(c =>
        {
            c.Slot = 2;
            c.Style = "Balanced";
            c.Mentality = "Balanced";
            c.Lineup = [Player(1)];
            c.Bench = [12];
        }));

        Assert.Equal(["Switch slot", "Style", "Mentality", "Lineup", "Bench"], edit.Steps.Select(s => s.Action));
        Assert.Equal("slot 1", edit.Steps[0].From);
        Assert.Equal("slot 2", edit.Steps[0].To);
        Assert.All(edit.Steps.Where(s => s.Action is "Style" or "Mentality"), step => Assert.Null(step.From));
        Assert.Contains(edit.Notes, n => n.Contains("Slot 2 becomes the tactic the team plays"));
        Assert.Empty(_game.Writes);
    }

    [Fact]
    public async Task A_dry_run_after_a_formation_change_leaves_the_lineup_to_be_planned_later()
    {
        var edit = await Dry(Changes(c =>
        {
            c.Formation = new ByPhase<string> { InPossession = "3-4-3" };
            c.Lineup = [Player(1)];
        }));

        var lineup = edit.Steps.Last();
        Assert.Equal(("Lineup", "1 players", EditStepStatus.Planned), (lineup.Action, lineup.To, lineup.Status));
    }

    [Fact]
    public async Task A_dry_run_plans_position_moves_and_roles_from_the_lineup_as_given()
    {
        _game.RolesAt["DL"] = ["Fullback"];
        _game.RolesAt["DR"] = ["Fullback"];

        var edit = await Dry(Changes(c => c.Lineup = [Player(2, "DL", "Fullback", "DL"), Player(5, "DR", "Fullback", "DR")]));

        Assert.Contains(edit.Steps, s => s is { Action: "Move", Status: EditStepStatus.Planned });
        Assert.Contains(edit.Steps, s => s is { Action: "Role", Detail: "rated 15" });
        Assert.All(edit.Steps, s => Assert.Equal(EditStepStatus.Planned, s.Status));
        Assert.Empty(_game.Writes);
    }

    // ---- real runs

    [Fact]
    public async Task A_run_writes_in_the_games_order_and_marks_each_step_done()
    {
        var edit = await Apply(Changes(c =>
        {
            c.Style = "Gegenpress";
            c.Mentality = "Positive";
            c.TeamInstructions["Tempo"] = "Fast";
            c.Formation = new ByPhase<string> { InPossession = "3-4-3" };
        }));

        Assert.True(edit.Applied);
        Assert.Equal(["Style", "Mentality", "Team instruction", "Formation"], edit.Steps.Select(s => s.Action));
        Assert.All(edit.Steps, step => Assert.Equal(EditStepStatus.Done, step.Status));
        Assert.Equal(["style:Gegenpress", "mentality:Positive", "teamInstruction:Tempo=Fast", "formation:True=3-4-3"], _game.Writes);
    }

    [Fact]
    public async Task A_run_that_changes_slot_writes_it_first_and_then_the_rest()
    {
        var edit = await Apply(Changes(c =>
        {
            c.Slot = 2;
            c.Mentality = "Positive";
        }));

        Assert.Equal(["slot:2", "mentality:Positive"], _game.Writes);
        Assert.All(edit.Steps, step => Assert.Equal(EditStepStatus.Done, step.Status));
    }

    [Fact]
    public async Task A_write_the_game_answers_with_another_value_fails_and_stops_the_rest()
    {
        _game.Overrides["mentality"] = "Cautious";

        var edit = await Apply(Changes(c =>
        {
            c.Mentality = "Positive";
            c.TeamInstructions["Tempo"] = "Fast";
        }));

        Assert.Equal([EditStepStatus.Failed, EditStepStatus.Skipped], edit.Steps.Select(s => s.Status));
        Assert.Equal("The game holds Cautious instead.", edit.Steps[0].Detail);
        Assert.Equal(["mentality:Positive"], _game.Writes);
    }

    [Fact]
    public async Task A_write_the_game_rejects_fails_with_its_message_and_stops_the_rest()
    {
        _game.Throws["style"] = new GameRejectedException("locked by the board");

        var edit = await Apply(Changes(c =>
        {
            c.Style = "Gegenpress";
            c.Mentality = "Positive";
        }));

        Assert.Equal(EditStepStatus.Failed, edit.Steps[0].Status);
        Assert.Equal("locked by the board", edit.Steps[0].Detail);
        Assert.Equal(EditStepStatus.Skipped, edit.Steps[1].Status);
    }

    [Fact]
    public async Task A_game_that_goes_away_after_some_writes_keeps_what_was_done_and_says_so()
    {
        _game.ReadsFailAfterWrites = 1;

        var edit = await Apply(Changes(c =>
        {
            c.Style = "Gegenpress";
            c.Mentality = "Positive";
        }));

        Assert.Equal(EditStepStatus.Done, edit.Steps.Single().Status);
        Assert.Contains(edit.Notes, n => n.Contains("The game stopped answering partway") && n.Contains("check get_tactics"));
    }

    [Fact]
    public async Task A_write_that_finds_the_game_gone_is_a_failed_step_not_a_lost_edit()
    {
        _game.Throws["style"] = new GameUnavailableException("down");

        var edit = await Apply(Changes(c => c.Style = "Gegenpress"));

        Assert.Equal(EditStepStatus.Failed, edit.Steps.Single().Status);
    }

    // ---- lineups

    [Fact]
    public async Task Changing_a_players_position_and_role_moves_him_first_then_sets_the_role_for_the_new_position()
    {
        _game.RolesAt["ST"] = ["Poacher"];

        var edit = await Apply(Changes(c => c.Lineup = [Player(6, "ST", "Poacher", "ST", "Poacher")]));

        Assert.Equal(["Move", "Move", "Role", "Role"], edit.Steps.Select(s => s.Action));
        Assert.All(edit.Steps, step => Assert.Equal(EditStepStatus.Done, step.Status));
        Assert.Equal(["move:5:True=ST", "move:5:False=ST", "role:5:True=Poacher", "role:5:False=Poacher"], _game.Writes);
    }

    [Fact]
    public async Task Two_players_swapping_positions_go_through_a_free_spot()
    {
        // DR and DL trade places: neither spot is free, so one parks first.
        var edit = await Apply(Changes(c => c.Lineup = [Player(2, "DL", outPosition: "DL"), Player(5, "DR", outPosition: "DR")]));

        var inPossession = edit.Steps.Where(s => s.Action == "Move" && s.Subject!.Contains("in possession")).ToList();
        Assert.Equal(3, inPossession.Count);
        Assert.All(edit.Steps, step => Assert.Equal(EditStepStatus.Done, step.Status));
        Assert.Equal("DL", _game.Tactic.Lineup[1].Position.InPossession!.Code);
        Assert.Equal("DR", _game.Tactic.Lineup[4].Position.InPossession!.Code);
    }

    [Fact]
    public async Task A_newcomer_is_picked_into_the_slot_of_a_player_who_is_dropped_and_the_pick_is_verified()
    {
        var lineup = Enumerable.Range(1, 10).Select(id => Player(id)).Append(Player(12, "STR", outPosition: "STR")).ToList();

        var edit = await Apply(Changes(c => c.Lineup = lineup));

        var pick = Assert.Single(edit.Steps, s => s.Action == "Pick");
        Assert.Equal(("slot 10", "Player 11", "Player 12", EditStepStatus.Done), (pick.Subject, pick.From, pick.To, pick.Status));
        Assert.Equal(12, _game.Tactic.Lineup[10].PlayerId);
        Assert.Contains(edit.Notes, n => n.Contains("shared by every slot"));
    }

    [Fact]
    public async Task A_pick_the_game_did_not_keep_is_marked_failed_and_stops_the_rest()
    {
        _game.IgnorePicks = true;
        var lineup = Enumerable.Range(1, 10).Select(id => Player(id)).Append(Player(12, "STR", role: "Poacher", outPosition: "STR")).ToList();

        var edit = await Apply(Changes(c => c.Lineup = lineup));

        var pick = Assert.Single(edit.Steps, s => s.Action == "Pick");
        Assert.Equal(EditStepStatus.Failed, pick.Status);
        Assert.Equal("The game holds Player 11 there instead.", pick.Detail);
        Assert.DoesNotContain(_game.Writes, w => w.StartsWith("role"));
    }

    [Fact]
    public async Task Two_slots_left_sharing_a_position_fail_before_anything_is_moved()
    {
        // Player 2 (DR) is told to play DL, which player 5 keeps: the shape would have two DL.
        var edit = await Apply(Changes(c => c.Lineup = [Player(2, "DL", outPosition: "DL")]));

        var step = Assert.Single(edit.Steps);
        Assert.Equal(("Positions", EditStepStatus.Failed), (step.Action, step.Status));
        Assert.Contains("Two slots would share a position in possession", step.Detail);
        Assert.DoesNotContain(_game.Writes, w => w.StartsWith("move"));
    }

    [Fact]
    public async Task A_position_taken_by_a_player_not_listed_is_refused_in_a_dry_run_too()
    {
        var edit = await Dry(Changes(c => c.Lineup = [Player(1, "DR", outPosition: "DR")]));

        var step = Assert.Single(edit.Steps, s => s.Action == "Positions");
        Assert.Contains("Two slots would share", step.Detail);
    }

    [Fact]
    public async Task A_role_already_held_is_not_written_again()
    {
        _game.Tactic.Lineup[0].Role.InPossession = "Keeper";
        _game.RolesAt["GK"] = ["Keeper"];

        var edit = await Apply(Changes(c => c.Lineup = [Player(1, role: "Keeper")]));

        Assert.Empty(edit.Steps);
        Assert.Empty(_game.Writes);
    }

    [Fact]
    public async Task Player_instructions_set_the_named_one_and_clear_the_group_that_is_not_named()
    {
        _game.Instructions[(0, true)] = new Dictionary<string, PlayerInstructionSetting>
        {
            ["Dribble"] = new("More", false),
            ["Passing"] = new("Direct", false)
        };

        var edit = await Apply(Changes(c => c.Lineup = [new LineupChange
        {
            PlayerId = 1,
            Instructions = new ByPhase<List<string>> { InPossession = ["Less"] }
        }]));

        Assert.Equal(["Dribble", "Passing"], edit.Steps.Select(s => s.Subject!.Split(": ")[1]));
        Assert.Equal(("More", "Less"), (edit.Steps[0].From, edit.Steps[0].To));
        Assert.Equal(("Direct", "None"), (edit.Steps[1].From, edit.Steps[1].To));
        Assert.Contains("instruction:0:True:Dribble=Less", _game.Writes);
        Assert.Contains("instruction:0:True:Passing=None", _game.Writes);
    }

    [Fact]
    public async Task A_group_the_role_locks_cannot_be_changed_but_can_be_left_as_it_is()
    {
        _game.Instructions[(0, true)] = new Dictionary<string, PlayerInstructionSetting>
        {
            ["Dribble"] = new("More", true),
            ["Passing"] = new(null, false)
        };

        var kept = await Apply(Changes(c => c.Lineup = [new LineupChange { PlayerId = 1, Instructions = new ByPhase<List<string>> { InPossession = ["More"] } }]));
        Assert.Empty(kept.Steps);

        var refused = await Apply(Changes(c => c.Lineup = [new LineupChange { PlayerId = 1, Instructions = new ByPhase<List<string>> { InPossession = ["Less"] } }]));
        var step = Assert.Single(refused.Steps);
        Assert.Equal(EditStepStatus.Failed, step.Status);
        Assert.Contains("The role or position sets Dribble to More", step.Detail);
    }

    // ---- bench

    [Fact]
    public async Task The_bench_is_filled_place_by_place_and_checked_afterwards()
    {
        var edit = await Apply(Changes(c => c.Bench = [12, 13]));

        Assert.Equal(["place 1", "place 2"], edit.Steps.Select(s => s.Subject));
        Assert.All(edit.Steps, step => Assert.Equal(EditStepStatus.Done, step.Status));
        Assert.Equal("Player 13", _game.Tactic.Bench[1].PlayerName);
    }

    [Fact]
    public async Task A_bench_place_that_already_holds_the_player_is_left_alone()
    {
        _game.Tactic.Bench[0].PlayerId = 12;
        _game.Tactic.Bench[0].PlayerName = "Player 12";

        var edit = await Apply(Changes(c => c.Bench = [12]));

        Assert.Empty(edit.Steps);
    }

    [Fact]
    public async Task A_bench_pick_the_game_did_not_keep_fails()
    {
        _game.IgnorePicks = true;

        var edit = await Apply(Changes(c => c.Bench = [12]));

        var step = Assert.Single(edit.Steps);
        Assert.Equal(EditStepStatus.Failed, step.Status);
        Assert.Contains("The game holds nobody there instead", step.Detail);
    }

    [Fact]
    public async Task A_bench_with_a_player_twice_or_with_a_starter_is_refused()
    {
        Assert.Contains("Player 12 is listed 2 times", Messages(await _editing.SetTacticAsync(Changes(c => c.Bench = [12, 12]), apply: false)));
        Assert.Contains("Player 3 starts", Messages(await _editing.SetTacticAsync(Changes(c => c.Bench = [3]), apply: false)));
    }

    [Fact]
    public async Task The_bench_is_checked_against_the_eleven_the_edit_leaves()
    {
        var lineup = Enumerable.Range(1, 10).Select(id => Player(id)).Append(Player(12, "STR", outPosition: "STR")).ToList();

        // Player 11 leaves the eleven in the same edit, so he can take a bench place; player 12 now starts.
        var allowed = await _editing.SetTacticAsync(Changes(c =>
        {
            c.Lineup = lineup;
            c.Bench = [11];
        }), apply: false);
        var refused = await _editing.SetTacticAsync(Changes(c =>
        {
            c.Lineup = lineup;
            c.Bench = [12];
        }), apply: false);

        Assert.True(allowed.IsSuccess);
        Assert.Contains("Player 12 starts", Messages(refused));
    }

    // ---- a game that behaves like the tactics screen

    private sealed class FakeTacticGame : ITacticEditorGameClient
    {
        private static readonly string[] Shapes = ["4-4-2", "3-4-3", "5-3-2"];
        private int _writesDone;

        public List<string> Writes { get; } = [];
        public Dictionary<string, string> Overrides { get; } = [];
        public Dictionary<string, Exception> Throws { get; } = [];
        public Dictionary<string, List<string>> RolesAt { get; } = [];
        public Dictionary<(int, bool), Dictionary<string, PlayerInstructionSetting>> Instructions { get; } = [];
        public bool FailReads { get; set; }
        public int? ReadsFailAfterWrites { get; set; }
        public bool IgnorePicks { get; set; }
        public int RoleCalls { get; private set; }

        public TacticOptions Options { get; } = new()
        {
            ActiveSlot = 1,
            Styles = [new("Balanced", null), new("Gegenpress", null)],
            Mentalities = [new("Balanced", null), new("Positive", null), new("Cautious", null)],
            Formations = new ByPhase<List<TacticOption>>
            {
                InPossession = [.. Shapes.Select(s => new TacticOption(s, null))],
                OutOfPossession = [.. Shapes.Select(s => new TacticOption(s, null))]
            },
            TeamInstructions = [new TeamInstructionOptions { Key = "Tempo", Options = [new("Slow", null), new("Fast", null)] }],
            PlayerInstructions =
            [
                new PlayerInstructionGroup { Key = "Dribble", InPossession = true, Options = [new("More", null), new("Less", null), new("None", null)] },
                new PlayerInstructionGroup { Key = "Passing", InPossession = true, Options = [new("Direct", null), new("Short", null)] }
            ],
            Roles = new ByPhase<List<string>>
            {
                InPossession = ["Keeper", "SweeperKeeper", "Stopper", "Fullback", "Playmaker", "Poacher"],
                OutOfPossession = ["Keeper", "Stopper", "Fullback", "Playmaker", "Poacher"]
            }
        };

        // Players 1-11 start (slot index = id - 1), 12-20 don't; the bench's places are 11 to 17, all empty.
        public EditableTactic Tactic { get; } = Build();

        private static EditableTactic Build()
        {
            string[] positions = ["GK", "DR", "DCL", "DCR", "DL", "DML", "DMR", "MR", "ML", "STL", "STR"];

            return new EditableTactic
            {
                ActiveSlot = 1,
                Slots = [1, 2, 3],
                Style = "Balanced",
                Mentality = "Balanced",
                Formation = new ByPhase<string> { InPossession = "4-4-2", OutOfPossession = "4-4-2" },
                TeamInstructions = new Dictionary<string, string?> { ["Tempo"] = "Slow" },
                Lineup = [.. positions.Select((code, index) =>
                {
                    TacticalPosition.TryParse(code, out var position);
                    return new EditableSlot
                    {
                        Index = index,
                        PlayerId = index + 1,
                        PlayerName = $"Player {index + 1}",
                        Position = new ByPhase<TacticalPosition> { InPossession = position, OutOfPossession = position },
                        Role = new ByPhase<string> { InPossession = "Stopper", OutOfPossession = "Stopper" }
                    };
                })],
                Bench = [.. Enumerable.Range(11, 7).Select(index => new BenchPlace { Index = index })],
                Squad = Enumerable.Range(1, 20).ToDictionary(id => id, id => $"Player {id}")
            };
        }

        public Task<TacticOptions> GetOptionsAsync(CancellationToken cancellationToken = default) => Read(() => Options);

        public Task<EditableTactic> GetTacticAsync(CancellationToken cancellationToken = default) => Read(() => Tactic);

        public Task<List<RoleRating>> GetRolesAsync(int playerId, PitchPosition position, bool inPossession, CancellationToken cancellationToken = default)
        {
            RoleCalls++;
            var keys = RolesAt.GetValueOrDefault(position.ToString()) ?? ["Keeper", "Stopper", "Fullback", "Playmaker", "Poacher"];
            return Task.FromResult(keys.Select(key => new RoleRating { Key = key, Role = key, Rating = new Rating(15, 15) }).ToList());
        }

        public Task<Dictionary<string, PlayerInstructionSetting>> GetPlayerInstructionsAsync(int index, bool inPossession, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(Instructions.GetValueOrDefault((index, inPossession)) ?? []);
        }

        public Task SwitchSlotAsync(int slot, CancellationToken cancellationToken = default)
        {
            Record("slot", $"{slot}", "slot");
            Tactic.ActiveSlot = slot;
            return Task.CompletedTask;
        }

        public Task<WriteOutcome> SetStyleAsync(string style, CancellationToken cancellationToken = default)
        {
            var before = Tactic.Style;
            Record("style", style, "style");
            Tactic.Style = style;
            return Outcome("style", before, style);
        }

        public Task<WriteOutcome> SetMentalityAsync(string mentality, CancellationToken cancellationToken = default)
        {
            var before = Tactic.Mentality;
            Record("mentality", mentality, "mentality");
            Tactic.Mentality = mentality;
            return Outcome("mentality", before, mentality);
        }

        public Task<WriteOutcome> SetTeamInstructionAsync(string instruction, string option, CancellationToken cancellationToken = default)
        {
            var before = Tactic.TeamInstructions.GetValueOrDefault(instruction);
            Record("teamInstruction", $"{instruction}={option}", "teamInstruction");
            Tactic.TeamInstructions[instruction] = option;
            return Outcome("teamInstruction", before, option);
        }

        public Task<WriteOutcome> SetFormationAsync(bool inPossession, string formation, CancellationToken cancellationToken = default)
        {
            var before = Tactic.Formation.For(inPossession);
            Record("formation", $"{inPossession}={formation}", "formation");

            if (inPossession)
            {
                Tactic.Formation.InPossession = formation;
            }
            else
            {
                Tactic.Formation.OutOfPossession = formation;
            }

            return Outcome("formation", before, formation);
        }

        public Task MoveAsync(int index, bool inPossession, TacticalPosition position, CancellationToken cancellationToken = default)
        {
            Record("move", $"{index}:{inPossession}={position.Code}", "move");

            if (inPossession)
            {
                Tactic.Lineup[index].Position.InPossession = position;
            }
            else
            {
                Tactic.Lineup[index].Position.OutOfPossession = position;
            }

            return Task.CompletedTask;
        }

        public Task PickAsync(int index, int playerId, CancellationToken cancellationToken = default)
        {
            Record("pick", $"{index}={playerId}", "pick");

            if (IgnorePicks)
            {
                return Task.CompletedTask;
            }

            var name = Tactic.Squad[playerId];

            if (index < Tactic.Lineup.Count)
            {
                Tactic.Lineup[index].PlayerId = playerId;
                Tactic.Lineup[index].PlayerName = name;
            }
            else
            {
                var place = Tactic.Bench.Single(p => p.Index == index);
                place.PlayerId = playerId;
                place.PlayerName = name;
            }

            return Task.CompletedTask;
        }

        public Task<WriteOutcome> SetRoleAsync(int index, bool inPossession, string role, CancellationToken cancellationToken = default)
        {
            var before = Tactic.Lineup[index].Role.For(inPossession);
            Record("role", $"{index}:{inPossession}={role}", "role");

            if (inPossession)
            {
                Tactic.Lineup[index].Role.InPossession = role;
            }
            else
            {
                Tactic.Lineup[index].Role.OutOfPossession = role;
            }

            return Outcome("role", before, role);
        }

        public Task<WriteOutcome> SetPlayerInstructionAsync(
            int index, bool inPossession, string group, string option, CancellationToken cancellationToken = default)
        {
            Record("instruction", $"{index}:{inPossession}:{group}={option}", "instruction");
            return Task.FromResult(new WriteOutcome(null, option));
        }

        private void Record(string kind, string text, string throwKey)
        {
            if (Throws.TryGetValue(throwKey, out var exception))
            {
                throw exception;
            }

            Writes.Add($"{kind}:{text}");
            _writesDone++;
        }

        private Task<WriteOutcome> Outcome(string kind, string? before, string after)
        {
            return Task.FromResult(new WriteOutcome(before, Overrides.GetValueOrDefault(kind, after)));
        }

        private Task<T> Read<T>(Func<T> read)
        {
            if (FailReads || (ReadsFailAfterWrites is { } limit && _writesDone >= limit && _writesDone > 0))
            {
                throw new GameUnavailableException("down");
            }

            return Task.FromResult(read());
        }
    }
}
