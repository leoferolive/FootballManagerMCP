using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Application.Services;
using FootballManager.Domain.Training;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace FootballManager.Tests;

public class TrainingServiceTests
{
    private const int Keeper = 1;
    private const int Winger = 2;
    private const int Injured = 3;
    private const string Tuesday = "2026-10-06";
    private const string Monday = "2026-10-05";

    private readonly ITrainingGameClient _game = Substitute.For<ITrainingGameClient>();
    private readonly TrainingService _training;

    public TrainingServiceTests()
    {
        _training = new TrainingService(_game);
        _game.GetTrainingAsync(Arg.Any<CancellationToken>()).Returns(Training());
    }

    [Fact]
    public async Task Nothing_to_change_is_refused_without_asking_the_game()
    {
        var result = await _training.SetTrainingAsync(new TrainingEdits(), apply: false);

        Assert.True(result.IsFailed);
        await _game.DidNotReceiveWithAnyArgs().GetTrainingAsync(default);
    }

    [Fact]
    public async Task A_dry_run_fails_like_applying_when_the_game_lacks_an_id()
    {
        _game.EnsureWritableAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new GameIncompatibleException("The game has no \"X\"."));

        await Assert.ThrowsAsync<GameIncompatibleException>(() =>
            _training.SetTrainingAsync(Edits([new() { PlayerId = Keeper, Focus = 31 }]), apply: false));
        await _game.DidNotReceiveWithAnyArgs().GetTrainingAsync(default);
    }

    [Fact]
    public async Task A_player_named_twice_is_refused()
    {
        var result = await _training.SetTrainingAsync(Edits(players: [new() { PlayerId = Keeper, Focus = 31 }, new() { PlayerId = Keeper, Intensity = 0 }]), apply: false);

        Assert.True(result.IsFailed);
    }

    [Fact]
    public async Task The_dry_run_plans_from_what_is_set_and_sends_nothing()
    {
        var changes = (await _training.SetTrainingAsync(
            Edits([new() { PlayerId = Keeper, Focus = 31 }], [new() { Date = Tuesday, Slot = 0, Session = 304 }]), apply: false)).Value;

        var keeper = Assert.Single(changes.Players);
        Assert.Equal(32, keeper.Focus!.From!.Id);
        Assert.Equal(31, keeper.Focus.To!.Id);
        Assert.Null(keeper.Focus.Done);
        var session = Assert.Single(changes.Sessions);
        Assert.Equal(303, session.Change.From!.Id);
        Assert.Equal(304, session.Change.To!.Id);
        Assert.False(changes.Applied);
        await _game.DidNotReceiveWithAnyArgs().SetFocusAsync(default, default);
        await _game.DidNotReceiveWithAnyArgs().SetSessionAsync(default!, default, default, default);
    }

    [Fact]
    public async Task A_focus_the_player_is_not_offered_is_refused()
    {
        var result = await _training.SetTrainingAsync(Edits([new() { PlayerId = Winger, Focus = 31 }]), apply: false);

        var error = Assert.IsType<ValidationError>(result.Errors.Single());
        Assert.Contains("can't take focus 31", error.ErrorMessages.Single());
    }

    [Fact]
    public async Task An_injured_player_takes_a_focus_but_not_an_intensity()
    {
        var intensity = await _training.SetTrainingAsync(Edits([new() { PlayerId = Injured, Intensity = 0 }]), apply: false);
        var focus = await _training.SetTrainingAsync(Edits([new() { PlayerId = Injured, Focus = 9 }]), apply: false);

        Assert.True(intensity.IsFailed);
        Assert.Equal(9, focus.Value.Players.Single().Focus!.To!.Id);
    }

    [Theory]
    [InlineData(Monday, 0, 304)]
    [InlineData(Tuesday, 0, 999)]
    [InlineData("2026-12-25", 0, 304)]
    public async Task A_session_the_game_does_not_offer_is_refused(string date, int slot, int session)
    {
        var result = await _training.SetTrainingAsync(Edits(sessions: [new() { Date = date, Slot = slot, Session = session }]), apply: false);

        Assert.True(result.IsFailed);
    }

    [Fact]
    public async Task What_is_already_set_is_left_out_with_a_note()
    {
        var changes = (await _training.SetTrainingAsync(
            Edits([new() { PlayerId = Keeper, Focus = 32 }, new() { PlayerId = Winger, Intensity = TrainingService.AutomaticIntensity }]), apply: false)).Value;

        Assert.Empty(changes.Players);
        Assert.Equal(2, changes.Notes.Count);
    }

    [Fact]
    public async Task Applying_sends_each_change_and_reads_it_back()
    {
        var after = Training();
        after.Players[0].Focus = new TrainingOption { Id = 31, Name = "Couverture GB" };
        after.Weeks[0].Days[1].Sessions[0].Type = 304;
        _game.GetTrainingAsync(Arg.Any<CancellationToken>()).Returns(Training(), after);

        var changes = (await _training.SetTrainingAsync(
            Edits([new() { PlayerId = Keeper, Focus = 31 }], [new() { Date = Tuesday, Slot = 0, Session = 304 }]), apply: true)).Value;

        await _game.Received(1).SetFocusAsync(Keeper, 31, Arg.Any<CancellationToken>());
        await _game.Received(1).SetSessionAsync(Tuesday, 0, 303, 304, Arg.Any<CancellationToken>());
        Assert.True(changes.Players.Single().Focus!.Done);
        Assert.True(changes.Sessions.Single().Change.Done);
        Assert.Empty(changes.Notes);
    }

    [Fact]
    public async Task A_rest_is_done_once_the_game_shows_him_resting()
    {
        // Asked for 3 days, the game shows the days left: 4, counting today.
        var after = Training();
        after.Players[0].Intensity = new TrainingOption { Id = 13, Name = "4 jours" };
        after.Players[0].RestDays = 4;
        _game.GetTrainingAsync(Arg.Any<CancellationToken>()).Returns(Training(), after);

        var changes = (await _training.SetTrainingAsync(Edits([new() { PlayerId = Keeper, Intensity = 12 }]), apply: true)).Value;

        await _game.Received(1).SetIntensityAsync(Keeper, 12, Arg.Any<CancellationToken>());
        Assert.True(changes.Players.Single().Intensity!.Done);
    }

    [Fact]
    public async Task The_first_change_the_game_refuses_stops_the_rest()
    {
        _game.SetFocusAsync(Keeper, 31, Arg.Any<CancellationToken>()).ThrowsAsync(new GameRejectedException("no"));

        var changes = (await _training.SetTrainingAsync(
            Edits([new() { PlayerId = Keeper, Focus = 31 }], [new() { Date = Tuesday, Slot = 0, Session = 304 }]), apply: true)).Value;

        await _game.DidNotReceiveWithAnyArgs().SetSessionAsync(default!, default, default, default);
        Assert.False(changes.Players.Single().Focus!.Done);
        Assert.False(changes.Sessions.Single().Change.Done);
        Assert.Contains(changes.Notes, note => note.Contains("didn't take"));
        Assert.Equal("1 Failed, 1 Skipped", changes.Summary);
    }

    [Fact]
    public async Task The_dry_run_counts_every_change_as_planned()
    {
        var changes = (await _training.SetTrainingAsync(
            Edits([new() { PlayerId = Keeper, Focus = 31 }], [new() { Date = Tuesday, Slot = 0, Session = 304 }]), apply: false)).Value;

        Assert.Equal("2 Planned", changes.Summary);
    }

    [Fact]
    public async Task Changes_the_game_shows_count_as_done_and_one_it_doesnt_show_as_unknown()
    {
        var after = Training();
        after.Players[0].Focus = new TrainingOption { Id = 31, Name = "Focus" };
        _game.GetTrainingAsync(Arg.Any<CancellationToken>()).Returns(Training(), after);

        var changes = (await _training.SetTrainingAsync(
            Edits([new() { PlayerId = Keeper, Focus = 31 }], [new() { Date = Tuesday, Slot = 0, Session = 304 }]), apply: true)).Value;

        Assert.Equal("1 Done, 1 Unknown", changes.Summary);
    }

    [Fact]
    public async Task A_change_the_game_refused_stays_failed_even_if_the_read_back_shows_it()
    {
        _game.SetFocusAsync(Keeper, 31, Arg.Any<CancellationToken>()).ThrowsAsync(new GameRejectedException("no"));
        var after = Training();
        after.Players[0].Focus = new TrainingOption { Id = 31, Name = "Focus" };
        _game.GetTrainingAsync(Arg.Any<CancellationToken>()).Returns(Training(), after);

        var changes = (await _training.SetTrainingAsync(Edits([new() { PlayerId = Keeper, Focus = 31 }]), apply: true)).Value;

        Assert.True(changes.Players.Single().Focus!.Done);
        Assert.Equal("1 Failed", changes.Summary);
    }

    [Fact]
    public async Task A_change_never_sent_stays_skipped_even_if_the_game_already_shows_it()
    {
        // The keeper's focus is refused, which ends the run: the winger's is never sent, though the read back shows it.
        _game.SetFocusAsync(Keeper, 31, Arg.Any<CancellationToken>()).ThrowsAsync(new GameRejectedException("no"));
        var after = Training();
        after.Players[1].Focus = new TrainingOption { Id = 23, Name = "Passes" };
        _game.GetTrainingAsync(Arg.Any<CancellationToken>()).Returns(Training(), after);

        var changes = (await _training.SetTrainingAsync(
            Edits([new() { PlayerId = Keeper, Focus = 31 }, new() { PlayerId = Winger, Focus = 23 }]), apply: true)).Value;

        await _game.DidNotReceive().SetFocusAsync(Winger, Arg.Any<long>(), Arg.Any<CancellationToken>());
        Assert.Equal("1 Failed, 1 Skipped", changes.Summary);
    }

    [Fact]
    public async Task A_game_that_stops_answering_to_a_change_leaves_it_unknown_and_the_rest_skipped()
    {
        _game.SetFocusAsync(Keeper, 31, Arg.Any<CancellationToken>()).ThrowsAsync(new GameUnavailableException("timeout"));

        var changes = (await _training.SetTrainingAsync(
            Edits([new() { PlayerId = Keeper, Focus = 31 }], [new() { Date = Tuesday, Slot = 0, Session = 304 }]), apply: true)).Value;

        Assert.Equal("1 Unknown, 1 Skipped", changes.Summary);
    }

    [Fact]
    public async Task Cancelled_between_changes_the_rest_isnt_sent_and_the_note_says_how_many_were()
    {
        using var client = new CancellationTokenSource();
        _game.SetFocusAsync(Keeper, 31, Arg.Any<CancellationToken>()).Returns(_ =>
        {
            client.Cancel();
            return Task.CompletedTask;
        });

        var changes = (await _training.SetTrainingAsync(
            Edits([new() { PlayerId = Keeper, Focus = 31 }], [new() { Date = Tuesday, Slot = 0, Session = 304 }]), apply: true, client.Token)).Value;

        await _game.DidNotReceiveWithAnyArgs().SetSessionAsync(default!, default, default, default);
        await _game.Received(1).SetFocusAsync(Keeper, 31, Arg.Is<CancellationToken>(token => !token.CanBeCanceled));
        Assert.Contains(changes.Notes, note => note.Contains("cancelled after 1 of 2"));
    }

    [Fact]
    public async Task Cancelled_during_the_confirmation_read_says_all_changes_were_sent()
    {
        using var client = new CancellationTokenSource();
        _game.GetTrainingAsync(Arg.Any<CancellationToken>()).Returns(
            _ => Training(),
            _ =>
            {
                client.Cancel();
                throw new OperationCanceledException(client.Token);
            });

        var changes = (await _training.SetTrainingAsync(Edits([new() { PlayerId = Keeper, Focus = 31 }]), apply: true, client.Token)).Value;

        Assert.Contains(changes.Notes, note => note.Contains("all 1 changes were sent"));
        Assert.Equal("1 Done", changes.Summary);
    }

    [Fact]
    public async Task A_change_sent_whose_read_back_finds_the_game_gone_is_unknown_not_done()
    {
        _game.GetTrainingAsync(Arg.Any<CancellationToken>()).Returns(
            _ => Training(),
            _ => throw new GameUnavailableException("timeout"));

        var changes = (await _training.SetTrainingAsync(Edits([new() { PlayerId = Keeper, Focus = 31 }]), apply: true)).Value;

        Assert.Equal("1 Unknown", changes.Summary);
        Assert.Contains(changes.Notes, note => note.Contains("couldn't be read back"));
    }

    [Fact]
    public async Task Cancelled_after_a_change_the_game_didnt_answer_the_run_is_logged()
    {
        using var client = new CancellationTokenSource();
        var logger = new RecordingLogger<TrainingService>();
        _game.SetFocusAsync(Keeper, 31, Arg.Any<CancellationToken>()).Returns<Task>(_ =>
        {
            client.Cancel();
            throw new GameUnavailableException("timeout");
        });

        var changes = (await new TrainingService(_game, logger).SetTrainingAsync(
            Edits([new() { PlayerId = Keeper, Focus = 31 }]), apply: true, client.Token)).Value;

        Assert.Equal("1 Unknown", changes.Summary);
        Assert.Contains(logger.Entries, entry => entry.Message.Contains("set_training") && entry.Message.Contains("1 Unknown"));
    }

    [Fact]
    public async Task Cancelled_before_the_first_change_it_cancels_and_sends_nothing()
    {
        using var client = new CancellationTokenSource();
        _game.GetTrainingAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            client.Cancel();
            return Training();
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => _training.SetTrainingAsync(Edits([new() { PlayerId = Keeper, Focus = 31 }]), apply: true, client.Token));

        await _game.DidNotReceiveWithAnyArgs().SetFocusAsync(default, default);
    }

    [Fact]
    public async Task An_out_of_possession_role_is_planned_from_what_is_set_and_sent_once_applied()
    {
        var after = Training();
        after.Players[1].OutOfPossessionRoleId = -27;
        after.Players[1].OutOfPossessionRole = "Central de Antecipação";
        _game.GetTrainingAsync(Arg.Any<CancellationToken>()).Returns(Training(), Training(), after);

        var plan = (await _training.SetTrainingAsync(Edits([new() { PlayerId = Winger, OutOfPossessionRole = -27 }]), apply: false)).Value;

        var planned = Assert.Single(plan.Players).OutOfPossessionRole!;
        Assert.Equal(-28, planned.From!.Id);
        Assert.Equal(-27, planned.To!.Id);
        Assert.Equal("1 Planned", plan.Summary);
        await _game.DidNotReceiveWithAnyArgs().SetOutOfPossessionRoleAsync(default, default);

        var applied = (await _training.SetTrainingAsync(Edits([new() { PlayerId = Winger, OutOfPossessionRole = -27 }]), apply: true)).Value;

        await _game.Received(1).SetOutOfPossessionRoleAsync(Winger, -27, Arg.Any<CancellationToken>());
        Assert.True(applied.Players.Single().OutOfPossessionRole!.Done);
        Assert.Equal("1 Done", applied.Summary);
    }

    [Fact]
    public async Task An_out_of_possession_role_outside_the_players_choices_or_set_by_the_staff_is_refused()
    {
        var outside = await _training.SetTrainingAsync(Edits([new() { PlayerId = Keeper, OutOfPossessionRole = -27 }]), apply: false);
        var locked = await _training.SetTrainingAsync(Edits([new() { PlayerId = Injured, OutOfPossessionRole = -27 }]), apply: false);

        Assert.Contains("can't train out-of-possession role -27", Assert.IsType<ValidationError>(outside.Errors.Single()).ErrorMessages.Single());
        Assert.Contains("set by the staff", Assert.IsType<ValidationError>(locked.Errors.Single()).ErrorMessages.Single());
    }

    [Fact]
    public async Task No_out_of_possession_role_is_id_50_and_a_player_with_none_already_has_it()
    {
        var clear = (await _training.SetTrainingAsync(Edits([new() { PlayerId = Winger, OutOfPossessionRole = TrainingService.NoOutOfPossessionRole }]), apply: false)).Value;
        var already = (await _training.SetTrainingAsync(Edits([new() { PlayerId = Keeper, OutOfPossessionRole = TrainingService.NoOutOfPossessionRole }]), apply: false)).Value;

        Assert.Equal(50, clear.Players.Single().OutOfPossessionRole!.To!.Id);
        Assert.Empty(already.Players);
        Assert.Contains("already trains that out-of-possession role", Assert.Single(already.Notes));
    }

    [Fact]
    public async Task An_out_of_possession_role_the_game_does_not_show_counts_as_unknown()
    {
        var changes = (await _training.SetTrainingAsync(Edits([new() { PlayerId = Winger, OutOfPossessionRole = -27 }]), apply: true)).Value;

        Assert.False(changes.Players.Single().OutOfPossessionRole!.Done);
        Assert.Equal("1 Unknown", changes.Summary);
    }

    [Fact]
    public async Task A_position_and_role_are_planned_against_the_players_own_choices_and_read_back()
    {
        _game.GetPositionChoicesAsync(Winger, Arg.Any<CancellationToken>()).Returns(PositionChoices());
        var before = Training();
        before.Players[1].FollowsMatchRole = true;
        var after = Training();
        after.Players[1].FollowsMatchRole = false;
        after.Players[1].Position = "DR";
        after.Players[1].RoleKey = "InvertedFullBack";
        _game.GetTrainingAsync(Arg.Any<CancellationToken>()).Returns(before, before, after);

        var plan = (await _training.SetTrainingAsync(Edits([new() { PlayerId = Winger, Position = "DR", Role = "InvertedFullBack" }]), apply: false)).Value;

        Assert.Equal("match", plan.Players.Single().PositionRole!.From!.Name);
        Assert.Equal("DR: Lateral Invertido", plan.Players.Single().PositionRole!.To!.Name);
        await _game.DidNotReceiveWithAnyArgs().SetPositionAsync(default, default!, default);

        var applied = (await _training.SetTrainingAsync(Edits([new() { PlayerId = Winger, Position = "DR", Role = "InvertedFullBack" }]), apply: true)).Value;

        await _game.Received(1).SetPositionAsync(Winger, "DR", "InvertedFullBack", Arg.Any<CancellationToken>());
        Assert.True(applied.Players.Single().PositionRole!.Done);
        Assert.Equal("1 Done", applied.Summary);
    }

    [Fact]
    public async Task A_role_alone_means_his_current_training_position_and_match_takes_no_role()
    {
        _game.GetPositionChoicesAsync(Winger, Arg.Any<CancellationToken>()).Returns(PositionChoices());
        var training = Training();
        training.Players[1].FollowsMatchRole = false;
        training.Players[1].Position = "DC";
        training.Players[1].RoleKey = "CentreBack";
        training.Players[1].RoleName = "Defesa Central";
        _game.GetTrainingAsync(Arg.Any<CancellationToken>()).Returns(training);

        var role = (await _training.SetTrainingAsync(Edits([new() { PlayerId = Winger, Role = "BallPlayingDefender" }]), apply: false)).Value;
        var match = (await _training.SetTrainingAsync(Edits([new() { PlayerId = Winger, Position = "match" }]), apply: false)).Value;
        var withRole = await _training.SetTrainingAsync(Edits([new() { PlayerId = Winger, Position = "match", Role = "CentreBack" }]), apply: false);

        Assert.Equal("DC: Defesa Central", role.Players.Single().PositionRole!.From!.Name);
        Assert.Equal("DC: Central de Construção", role.Players.Single().PositionRole!.To!.Name);
        Assert.Equal("match", match.Players.Single().PositionRole!.To!.Name);
        Assert.True(withRole.IsFailed);
    }

    [Fact]
    public async Task A_position_or_role_the_player_is_not_offered_is_refused_and_one_already_set_is_left_out()
    {
        _game.GetPositionChoicesAsync(Winger, Arg.Any<CancellationToken>()).Returns(PositionChoices());
        var training = Training();
        training.Players[1].FollowsMatchRole = false;
        training.Players[1].Position = "DC";
        training.Players[1].RoleKey = "CentreBack";
        _game.GetTrainingAsync(Arg.Any<CancellationToken>()).Returns(training);

        var position = await _training.SetTrainingAsync(Edits([new() { PlayerId = Winger, Position = "ST", Role = "Poacher" }]), apply: false);
        var role = await _training.SetTrainingAsync(Edits([new() { PlayerId = Winger, Position = "DR", Role = "Poacher" }]), apply: false);
        var noRole = await _training.SetTrainingAsync(Edits([new() { PlayerId = Winger, Position = "DR" }]), apply: false);
        var same = (await _training.SetTrainingAsync(Edits([new() { PlayerId = Winger, Position = "DC", Role = "CentreBack" }]), apply: false)).Value;

        Assert.Contains("can't train in ST", Assert.IsType<ValidationError>(position.Errors.Single()).ErrorMessages.Single());
        Assert.Contains("can't train as Poacher in DR", Assert.IsType<ValidationError>(role.Errors.Single()).ErrorMessages.Single());
        Assert.True(noRole.IsFailed);
        Assert.Empty(same.Players);
        Assert.Contains("already trains that position and role", Assert.Single(same.Notes));
    }

    [Fact]
    public async Task Position_options_are_only_read_when_asked_for_one_list_per_kind_of_player()
    {
        _game.GetPositionChoicesAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(PositionChoices());
        var training = Training();
        training.Players[0].Position = "GK";
        training.Players[1].Position = "MR";
        _game.GetTrainingAsync(Arg.Any<CancellationToken>()).Returns(training);

        Assert.Null((await _training.GetTrainingAsync()).Value.PositionOptions);
        await _game.DidNotReceiveWithAnyArgs().GetPositionChoicesAsync(default, default);
        var full = (await _training.GetTrainingAsync(includePositionOptions: true)).Value;

        Assert.NotNull(full.PositionOptions);
        Assert.NotNull(full.GoalkeeperPositionOptions);
        await _game.Received(1).GetPositionChoicesAsync(Winger, Arg.Any<CancellationToken>());
        await _game.Received(1).GetPositionChoicesAsync(Keeper, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Position_and_match_are_read_without_regard_to_case_and_the_keys_sent_are_the_games()
    {
        _game.GetPositionChoicesAsync(Winger, Arg.Any<CancellationToken>()).Returns(PositionChoices());
        var before = Training();
        before.Players[1].FollowsMatchRole = true;
        _game.GetTrainingAsync(Arg.Any<CancellationToken>()).Returns(before);

        var changes = (await _training.SetTrainingAsync(Edits([new() { PlayerId = Winger, Position = " dr ", Role = "invertedfullback" }]), apply: true)).Value;
        var match = await _training.SetTrainingAsync(Edits([new() { PlayerId = Winger, Position = "MATCH" }]), apply: false);

        await _game.Received(1).SetPositionAsync(Winger, "DR", "InvertedFullBack", Arg.Any<CancellationToken>());
        Assert.Equal("DR: Lateral Invertido", changes.Players.Single().PositionRole!.To!.Name);
        Assert.False(match.IsFailed);
    }

    [Fact]
    public async Task A_position_the_staff_set_is_refused()
    {
        _game.GetPositionChoicesAsync(Winger, Arg.Any<CancellationToken>()).Returns(PositionChoices());
        var training = Training();
        training.Players[1].CanEditPosition = false;
        _game.GetTrainingAsync(Arg.Any<CancellationToken>()).Returns(training);

        var result = await _training.SetTrainingAsync(Edits([new() { PlayerId = Winger, Position = "DR", Role = "InvertedFullBack" }]), apply: false);

        Assert.Contains("set by the staff", Assert.IsType<ValidationError>(result.Errors.Single()).ErrorMessages.Single());
    }

    private static List<PositionChoice> PositionChoices()
    {
        return
        [
            new PositionChoice { Position = "DR", Label = "Defesa (Direito)", Roles = [new RoleChoice { Key = "InvertedFullBack", Label = "Lateral Invertido" }] },
            new PositionChoice
            {
                Position = "DC", Label = "Defesa (Centro)",
                Roles = [new RoleChoice { Key = "CentreBack", Label = "Defesa Central" }, new RoleChoice { Key = "BallPlayingDefender", Label = "Central de Construção" }]
            }
        ];
    }

    private static TrainingEdits Edits(List<PlayerTrainingEdit>? players = null, List<SessionEdit>? sessions = null)
    {
        return new TrainingEdits { Players = players ?? [], Sessions = sessions ?? [] };
    }

    private static TrainingOverview Training()
    {
        return new TrainingOverview
        {
            Weeks =
            [
                new TrainingWeek
                {
                    StartDate = Monday,
                    Days =
                    [
                        new TrainingDay { Date = Monday, Sessions = [new TrainingSession { Slot = 0, Type = 600, Name = "Pas disponible", Category = -1 }] },
                        new TrainingDay
                        {
                            Date = Tuesday,
                            Sessions =
                            [
                                new TrainingSession { Slot = 0, Type = 303, Name = "Condition physique", Category = 3, CanEdit = true },
                                new TrainingSession { Slot = 1, Type = 200, Name = "Développement individuel", Category = 2, CanEdit = true }
                            ]
                        }
                    ]
                }
            ],
            SessionTypes =
            [
                new TrainingSessionCategory
                {
                    Id = 3,
                    Name = "Physique et récupération",
                    Sessions = [Option(303, "Condition physique"), Option(304, "Condition physique intensive")]
                }
            ],
            FocusOptions = [Option(-1, "---"), Option(9, "Vivacité"), Option(23, "Passes"), Option(31, "Couverture GB"), Option(32, "Relances (GB)")],
            IntensityOptions = [Option(-1, "Automatique"), Option(0, "Semi-intensité"), Option(1, "Intensité normale"), Option(12, "3 jours")],
            OutOfPossessionRoleOptions = [Option(-31, "Guarda-Redes"), Option(-28, "Defesa Central"), Option(-27, "Central de Antecipação"), Option(50, "---")],
            Players =
            [
                new PlayerTraining
                {
                    PlayerId = Keeper, Name = "Joe Massaro", CanEditPosition = true, CanEditFocus = true, CanEditIntensity = true, Focus = Option(32, "Relances (GB)"),
                    Intensity = Option(1, "Intensité normale"), FocusChoices = [-1, 9, 31, 32], IntensityChoices = [-1, 0, 1, 12],
                    CanEditOutOfPossessionRole = true, OutOfPossessionRoleChoices = [-31, 50]
                },
                new PlayerTraining
                {
                    PlayerId = Winger, Name = "Osian Dillon", CanEditPosition = true, CanEditFocus = true, CanEditIntensity = true, Intensity = Option(1, "Intensité normale"),
                    IntensityIsAutomatic = true, FocusChoices = [-1, 9, 23], IntensityChoices = [-1, 0, 1, 12],
                    CanEditOutOfPossessionRole = true, OutOfPossessionRoleId = -28, OutOfPossessionRole = "Defesa Central", OutOfPossessionRoleChoices = [-28, -27, 50]
                },
                new PlayerTraining { PlayerId = Injured, Name = "Adam Smith", CanEditFocus = true, FocusChoices = [-1, 9, 23], IntensityChoices = [-1, 0, 1, 12], OutOfPossessionRoleChoices = [-28, -27, 50] }
            ]
        };
    }

    private static TrainingOption Option(long id, string name)
    {
        return new TrainingOption { Id = id, Name = name };
    }
}
