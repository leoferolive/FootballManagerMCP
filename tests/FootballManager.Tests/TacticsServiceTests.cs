using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Application.Services;
using FootballManager.Domain.Database;
using FootballManager.Domain.Matches;
using FootballManager.Domain.Messages;
using FootballManager.Domain.Players;
using FootballManager.Domain.Tactics;
using FootballManager.Domain.Tactics.Editing;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace FootballManager.Tests;

public class TacticsServiceTests
{
    private readonly ITacticsGameClient _game = Substitute.For<ITacticsGameClient>();
    private readonly ITacticEditorGameClient _editor = Substitute.For<ITacticEditorGameClient>();
    private readonly TacticsService _service;

    public TacticsServiceTests()
    {
        _service = new TacticsService(_game, _editor);
        _editor.GetPlayerInstructionGroupsAsync(default).ReturnsForAnyArgs([]);
        _editor.GetPlayerInstructionsAsync(default, default, default).ReturnsForAnyArgs(new Dictionary<string, PlayerInstructionSetting>());
    }

    private static PlayerRoleRating Candidate(int id, int min, int max) => new() { PlayerId = id, Name = $"P{id}", Rating = new Rating(min, max) };

    [Fact]
    public async Task Role_options_are_listed_best_first_and_unrated_ones_last()
    {
        var position = new LineupPosition
        {
            InPossession = new PositionAssignment
            {
                RoleOptions =
                [
                    new RoleRating { Role = "Unrated" },
                    new RoleRating { Role = "Low", Rating = new Rating(8, 10) },
                    new RoleRating { Role = "High", Rating = new Rating(12, 15) },
                    new RoleRating { Role = "WiderHigh", Rating = new Rating(10, 15) }
                ]
            }
        };
        _game.GetTacticsAsync(default).ReturnsForAnyArgs(new TeamTactics
        {
            TeamName = "Real Vilanova",
            Active = new ActiveTactic { Lineup = [position] }
        });

        var tactics = (await _service.GetTacticsAsync()).Value;

        Assert.Equal(["High", "WiderHigh", "Low", "Unrated"], tactics.Active!.Lineup[0].InPossession.RoleOptions.Select(r => r.Role));
    }

    [Fact]
    public async Task Set_pieces_are_read_only_when_asked_for()
    {
        _game.GetTacticsAsync(default).ReturnsForAnyArgs(new TeamTactics { TeamName = "Real Vilanova" });
        _game.GetSetPiecesAsync(default).ReturnsForAnyArgs(new SetPieces { Captain = new SetPiecePlayer(1, "Fulano") });

        Assert.Null((await _service.GetTacticsAsync()).Value.SetPieces);
        await _game.DidNotReceiveWithAnyArgs().GetSetPiecesAsync(default);

        var tactics = (await _service.GetTacticsAsync(includeSetPieces: true)).Value;

        Assert.Equal("Fulano", tactics.SetPieces!.Captain!.Name);
    }

    [Fact]
    public async Task A_set_pieces_read_the_game_fails_leaves_the_tactics_with_a_warning()
    {
        _game.GetTacticsAsync(default).ReturnsForAnyArgs(new TeamTactics { TeamName = "Real Vilanova" });
        _game.GetSetPiecesAsync(default).ThrowsAsyncForAnyArgs(new GameUnavailableException("busy"));

        var tactics = (await _service.GetTacticsAsync(includeSetPieces: true)).Value;

        Assert.Null(tactics.SetPieces);
        Assert.Contains("set pieces unavailable: busy", tactics.Warnings);
    }

    [Fact]
    public async Task A_game_that_is_down_is_reported_as_unavailable_for_the_tactics()
    {
        _game.GetTacticsAsync(default).ThrowsAsyncForAnyArgs(new GameUnavailableException("down"));

        Assert.IsType<GameUnavailableError>((await _service.GetTacticsAsync()).Errors.Single());
    }

    [Theory]
    [InlineData("Striker")]
    [InlineData("3")]
    [InlineData("")]
    public async Task A_position_that_is_not_on_the_pitch_is_refused(string position)
    {
        var result = await _service.GetRoleFitAsync(position, true);

        Assert.Equal("position", Assert.IsType<ValidationError>(result.Errors.Single()).PropertyName);
        await _game.DidNotReceiveWithAnyArgs().GetRoleFitAsync(default, default, default);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(TacticsService.MaxPlayersPerRole + 1)]
    public async Task A_count_out_of_range_is_refused(int top)
    {
        var result = await _service.GetRoleFitAsync("DC", true, top);

        Assert.Equal("top", Assert.IsType<ValidationError>(result.Errors.Single()).PropertyName);
    }

    [Fact]
    public async Task Each_role_keeps_its_best_players_only_and_the_position_is_read_whatever_its_case()
    {
        _game.GetRoleFitAsync(PitchPosition.DC, false, Arg.Any<CancellationToken>()).Returns(new RoleFit
        {
            Position = PitchPosition.DC,
            Roles =
            [
                new RoleCandidates { Role = "Stopper", Players = [Candidate(1, 8, 10), Candidate(2, 12, 14), Candidate(3, 9, 14), Candidate(4, 15, 15)] }
            ]
        });

        var fit = (await _service.GetRoleFitAsync("dc", false, 3)).Value;

        Assert.Equal([4, 2, 3], fit.Roles.Single().Players.Select(p => p.PlayerId));
    }

    [Fact]
    public async Task A_game_that_is_down_is_reported_as_unavailable_for_a_role_fit()
    {
        _game.GetRoleFitAsync(default, default, default).ThrowsAsyncForAnyArgs(new GameUnavailableException("down"));

        Assert.IsType<GameUnavailableError>((await _service.GetRoleFitAsync("GK", true)).Errors.Single());
    }

    [Fact]
    public async Task Without_role_options_each_position_keeps_its_own_role_and_drops_the_alternatives()
    {
        var position = new LineupPosition
        {
            InPossession = new PositionAssignment
            {
                Role = "Winger",
                Rating = new Rating(12, 14),
                RoleOptions = [new RoleRating { Role = "Winger", Rating = new Rating(12, 14) }, new RoleRating { Role = "Other" }]
            }
        };
        _game.GetTacticsAsync(default).ReturnsForAnyArgs(new TeamTactics { TeamName = "Real Vilanova", Active = new ActiveTactic { Lineup = [position] } });

        var tactics = (await _service.GetTacticsAsync(includeRoleOptions: false)).Value;

        Assert.Empty(tactics.Active!.Lineup[0].InPossession.RoleOptions);
        Assert.Equal("Winger", tactics.Active.Lineup[0].InPossession.Role);
        Assert.Equal(new Rating(12, 14), tactics.Active.Lineup[0].InPossession.Rating);
    }

    [Fact]
    public async Task A_slot_is_passed_to_the_game_and_an_answer_without_the_active_tactic_is_fine()
    {
        _game.GetTacticsAsync(default, default).ReturnsForAnyArgs(new TeamTactics
        {
            TeamName = "Real Vilanova",
            Slots = [new TacticSlot { Slot = 2, Name = "4-4-2" }],
            Active = null
        });

        var tactics = (await _service.GetTacticsAsync(slot: 2)).Value;

        Assert.Null(tactics.Active);
        Assert.Equal([2], tactics.Slots.Select(s => s.Slot));
        await _game.Received(1).GetTacticsAsync(2, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(-1)]
    public async Task A_slot_outside_one_to_three_is_refused_without_reading_the_game(int slot)
    {
        var result = await _service.GetTacticsAsync(slot);

        Assert.Equal("slot", Assert.IsType<ValidationError>(result.Errors.Single()).PropertyName);
        await _game.DidNotReceiveWithAnyArgs().GetTacticsAsync(default, default);
    }

    [Fact]
    public async Task A_slot_the_game_does_not_have_is_refused()
    {
        _game.GetTacticsAsync(default, default).ReturnsForAnyArgs(new TeamTactics { TeamName = "Real Vilanova", Slots = [] });

        var result = await _service.GetTacticsAsync(slot: 3);

        Assert.Contains("isn't set up", Assert.IsType<ValidationError>(result.Errors.Single()).ErrorMessages.Single());
    }

    private static PlayerInstructionGroup Group(string key, string label, bool inPossession, params (string Key, string Label)[] options) => new()
    {
        Key = key,
        Label = label,
        InPossession = inPossession,
        Options = options.Select(o => new TacticOption(o.Key, o.Label)).ToList()
    };

    private void ActiveWith(params int[] indexes)
    {
        _game.GetTacticsAsync(default).ReturnsForAnyArgs(new TeamTactics
        {
            TeamName = "Real Vilanova",
            Active = new ActiveTactic { Lineup = indexes.Select(i => new LineupPosition { Index = i }).ToList() }
        });
    }

    [Fact]
    public async Task Player_instructions_come_per_slot_and_phase_with_keys_labels_and_locks()
    {
        ActiveWith(3);
        _editor.GetPlayerInstructionGroupsAsync(default).ReturnsForAnyArgs([
            Group("Shooting", "Finalizacao", true, ("ShootMore", "Rematar mais"), ("ShootLess", "Rematar menos")),
            Group("Dribbling", "Drible", true, ("DribbleMore", "Driblar mais")),
            Group("Crossing", "Cruzamentos", true, ("CrossMore", "Cruzar mais")),
            Group("Marking", "Marcacao", false, ("TightMarking", "Marcar de perto"))
        ]);
        _editor.GetPlayerInstructionsAsync(3, true, Arg.Any<CancellationToken>()).Returns(new Dictionary<string, PlayerInstructionSetting>
        {
            ["Shooting"] = new("ShootMore", false),
            ["Dribbling"] = new("None", true),
            ["Crossing"] = new("None", false),
            ["Marking"] = new("TightMarking", false)
        });
        _editor.GetPlayerInstructionsAsync(3, false, Arg.Any<CancellationToken>()).Returns(new Dictionary<string, PlayerInstructionSetting>
        {
            ["Marking"] = new("TightMarking", true)
        });

        var slot = (await _service.GetTacticsAsync()).Value.Active!.Lineup.Single();

        // Crossing is neither set nor locked: left out. Marking belongs to the other phase.
        Assert.Collection(slot.InPossession.Instructions!,
            shooting =>
            {
                Assert.Equal(("Shooting", "Finalizacao", "ShootMore", "Rematar mais", false),
                    (shooting.GroupKey, shooting.GroupLabel, shooting.OptionKey, shooting.OptionLabel, shooting.Locked));
            },
            dribbling =>
            {
                Assert.Equal("Dribbling", dribbling.GroupKey);
                Assert.Null(dribbling.OptionKey);
                Assert.Null(dribbling.OptionLabel);
                Assert.True(dribbling.Locked);
            });

        var marking = Assert.Single(slot.OutOfPossession.Instructions!);
        Assert.Equal(("Marking", "TightMarking", true), (marking.GroupKey, marking.OptionKey, marking.Locked));
    }

    [Fact]
    public async Task Player_instructions_are_left_out_when_not_asked_for_and_nothing_is_read()
    {
        ActiveWith(0, 1);

        var slot = (await _service.GetTacticsAsync(includePlayerInstructions: false)).Value.Active!.Lineup[0];

        Assert.Null(slot.InPossession.Instructions);
        await _editor.DidNotReceiveWithAnyArgs().GetPlayerInstructionsAsync(default, default, default);
    }

    [Fact]
    public async Task A_failed_instruction_read_leaves_that_slot_null_with_a_warning_and_the_rest_stands()
    {
        ActiveWith(0, 1);
        _editor.GetPlayerInstructionGroupsAsync(default).ReturnsForAnyArgs([Group("Shooting", "Shooting", true, ("ShootMore", "More"))]);
        _editor.GetPlayerInstructionsAsync(0, true, Arg.Any<CancellationToken>()).ThrowsAsync(new GameUnavailableException("timeout"));
        _editor.GetPlayerInstructionsAsync(1, true, Arg.Any<CancellationToken>())
            .Returns(new Dictionary<string, PlayerInstructionSetting> { ["Shooting"] = new("ShootMore", false) });

        var result = await _service.GetTacticsAsync();

        Assert.True(result.IsSuccess);
        var lineup = result.Value.Active!.Lineup;
        Assert.Null(lineup[0].InPossession.Instructions);
        Assert.Equal("ShootMore", lineup[1].InPossession.Instructions!.Single().OptionKey);
        Assert.Single(result.Value.Warnings, w => w.Contains("slot 0") && w.Contains("timeout"));
    }

    [Fact]
    public async Task A_failed_catalog_read_warns_once_and_skips_the_slots()
    {
        ActiveWith(0);
        _editor.GetPlayerInstructionGroupsAsync(default).ThrowsAsyncForAnyArgs(new GameUnavailableException("down"));

        var result = await _service.GetTacticsAsync();

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value.Active!.Lineup[0].InPossession.Instructions);
        Assert.Single(result.Value.Warnings);
    }

    [Fact]
    public async Task A_phase_with_nothing_set_or_locked_has_an_empty_list_not_null()
    {
        ActiveWith(0);
        _editor.GetPlayerInstructionGroupsAsync(default).ReturnsForAnyArgs([Group("Shooting", "Shooting", true, ("ShootMore", "More"))]);
        _editor.GetPlayerInstructionsAsync(0, true, Arg.Any<CancellationToken>())
            .Returns(new Dictionary<string, PlayerInstructionSetting> { ["Shooting"] = new("None", false) });

        var slot = (await _service.GetTacticsAsync()).Value.Active!.Lineup[0];

        Assert.Empty(slot.InPossession.Instructions!);
    }

    [Fact]
    public async Task When_the_game_stops_answering_the_reads_not_started_are_skipped_with_one_warning()
    {
        ActiveWith(Enumerable.Range(0, 11).ToArray());
        _editor.GetPlayerInstructionGroupsAsync(default).ReturnsForAnyArgs([Group("Shooting", "Shooting", true, ("ShootMore", "More"))]);
        var calls = 0;
        _editor.GetPlayerInstructionsAsync(default, default, default).ReturnsForAnyArgs<Dictionary<string, PlayerInstructionSetting>>(_ =>
        {
            Interlocked.Increment(ref calls);
            throw new GameUnavailableException("The game didn't answer in time.", new TaskCanceledException());
        });

        var result = await _service.GetTacticsAsync();

        Assert.True(result.IsSuccess);
        Assert.True(calls < 22, $"{calls} reads were made");
        Assert.Contains(result.Value.Warnings, w => w.Contains("stopped answering") && w.Contains($"{22 - calls} more"));
        Assert.All(result.Value.Active!.Lineup, position => Assert.Null(position.InPossession.Instructions));
    }

    [Fact]
    public async Task A_game_error_on_one_slot_does_not_skip_the_others()
    {
        ActiveWith(Enumerable.Range(0, 11).ToArray());
        _editor.GetPlayerInstructionGroupsAsync(default).ReturnsForAnyArgs([Group("Shooting", "Shooting", true, ("ShootMore", "More"))]);
        _editor.GetPlayerInstructionsAsync(0, true, Arg.Any<CancellationToken>())
            .ThrowsAsync(new GameUnavailableException("The game couldn't answer (500): gap"));

        var result = await _service.GetTacticsAsync();

        await _editor.ReceivedWithAnyArgs(22).GetPlayerInstructionsAsync(default, default, default);
        Assert.Single(result.Value.Warnings);
    }

    [Fact]
    public async Task A_cancelled_request_is_not_turned_into_warnings()
    {
        ActiveWith(0, 1);
        using var cancellation = new CancellationTokenSource();
        _editor.GetPlayerInstructionGroupsAsync(default).ReturnsForAnyArgs([Group("Shooting", "Shooting", true, ("ShootMore", "More"))]);
        _editor.GetPlayerInstructionsAsync(default, default, default).ReturnsForAnyArgs<Dictionary<string, PlayerInstructionSetting>>(_ =>
        {
            cancellation.Cancel();
            throw new OperationCanceledException(cancellation.Token);
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _service.GetTacticsAsync(cancellationToken: cancellation.Token));
    }
}
