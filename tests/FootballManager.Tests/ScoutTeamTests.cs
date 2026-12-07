using NSubstitute.ExceptionExtensions;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Application.Services;
using FootballManager.Domain.Scouting;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace FootballManager.Tests;

public class ScoutTeamTests
{
    private readonly IScoutingEditorGameClient _editor = Substitute.For<IScoutingEditorGameClient>();
    private readonly IScoutingGameClient _scouting = Substitute.For<IScoutingGameClient>();
    private readonly ScoutingEditingService _editing;

    public ScoutTeamTests()
    {
        _editing = new ScoutingEditingService(_editor, _scouting);
    }

    [Fact]
    public async Task A_dry_run_fails_like_applying_when_the_game_lacks_an_id()
    {
        _editor.EnsurePlayerMenuWritableAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new GameIncompatibleException("The game has no \"X\"."));

        await Assert.ThrowsAsync<GameIncompatibleException>(
            () => _editing.ScoutTeamAsync(1, null, ScoutingDuration.OneWeek, expectedPlayers: null, apply: false));
        await _editor.DidNotReceiveWithAnyArgs().GetTeamPlayersAsync(default);
    }

    [Fact]
    public async Task Applying_needs_the_count_the_user_agreed_to()
    {
        var result = await _editing.ScoutTeamAsync(1, null, ScoutingDuration.OneWeek, expectedPlayers: null, apply: true);

        Assert.True(result.IsFailed);
        await _editor.DidNotReceiveWithAnyArgs().GetTeamPlayersAsync(default);
    }

    [Fact]
    public async Task Nothing_is_sent_when_the_squad_no_longer_matches_the_agreed_count()
    {
        _editor.GetTeamPlayersAsync(1, Arg.Any<CancellationToken>()).Returns(new TeamPlayers
        {
            TeamId = 1,
            TeamName = "A team",
            Players = [new ScoutedPlayer { Id = 10, Name = "One" }, new ScoutedPlayer { Id = 11, Name = "Two" }]
        });
        _editor.GetMenuAsync(Arg.Any<int>(), PlayerMenuAction.AssignScout, Arg.Any<CancellationToken>()).Returns(AnyScoutMenu());

        var result = await _editing.ScoutTeamAsync(1, null, ScoutingDuration.OneWeek, expectedPlayers: 3, apply: true);

        Assert.True(result.IsFailed);
        await _editor.DidNotReceiveWithAnyArgs().RunMenuEntryAsync(default, default, default!);
    }

    [Fact]
    public async Task Nothing_is_sent_when_the_planned_players_are_not_the_ones_the_dry_run_showed()
    {
        _editor.GetTeamPlayersAsync(1, Arg.Any<CancellationToken>()).Returns(new TeamPlayers
        {
            TeamId = 1,
            TeamName = "A team",
            Players = [new ScoutedPlayer { Id = 10, Name = "One" }]
        });
        _editor.GetMenuAsync(Arg.Any<int>(), PlayerMenuAction.AssignScout, Arg.Any<CancellationToken>()).Returns(AnyScoutMenu());

        var result = await _editing.ScoutTeamAsync(1, null, ScoutingDuration.OneWeek, expectedPlayers: 1, apply: true, planMatches: steps => steps.SequenceEqual([new PlannedPlayer(11, PlayerMenuAction.AssignScout)]));

        Assert.True(result.HasError<PlanChangedError>());
        await _editor.DidNotReceiveWithAnyArgs().RunMenuEntryAsync(default, default, default!);
    }

    [Fact]
    public async Task A_player_whose_menu_comes_back_empty_is_skipped_with_that_reason_and_the_run_goes_on()
    {
        _editor.GetTeamPlayersAsync(1, Arg.Any<CancellationToken>()).Returns(new TeamPlayers
        {
            TeamId = 1,
            TeamName = "A team",
            Players = [new ScoutedPlayer { Id = 10, Name = "One" }, new ScoutedPlayer { Id = 11, Name = "Two" }]
        });
        _editor.GetMenuAsync(10, PlayerMenuAction.AssignScout, Arg.Any<CancellationToken>()).Returns([]);
        _editor.GetMenuAsync(11, PlayerMenuAction.AssignScout, Arg.Any<CancellationToken>()).Returns(AnyScoutMenu());

        var result = await _editing.ScoutTeamAsync(1, null, ScoutingDuration.OneWeek, expectedPlayers: null, apply: false);

        Assert.True(result.IsSuccess);
        var skipped = Assert.Single(result.Value.Skipped);
        Assert.Equal(10, skipped.PlayerId);
        Assert.Contains("empty scout menu", skipped.Reason);
        Assert.Equal(11, Assert.Single(result.Value.Players).PlayerId);
    }

    [Fact]
    public async Task Players_already_scouted_are_skipped()
    {
        _editor.GetTeamPlayersAsync(1, Arg.Any<CancellationToken>()).Returns(new TeamPlayers
        {
            TeamId = 1,
            TeamName = "A team",
            Players = [new ScoutedPlayer { Id = 10, Name = "One", IsBeingScouted = true }, new ScoutedPlayer { Id = 11, Name = "Two" }]
        });
        _editor.GetMenuAsync(Arg.Any<int>(), PlayerMenuAction.AssignScout, Arg.Any<CancellationToken>()).Returns(AnyScoutMenu());

        var change = (await _editing.ScoutTeamAsync(1, null, ScoutingDuration.OneWeek, expectedPlayers: null, apply: false)).Value;

        Assert.Equal(11, Assert.Single(change.Players).PlayerId);
        Assert.Equal(10, Assert.Single(change.Skipped).PlayerId);
    }

    private void TwoPlayers()
    {
        _editor.GetTeamPlayersAsync(1, Arg.Any<CancellationToken>()).Returns(new TeamPlayers
        {
            TeamId = 1,
            TeamName = "A team",
            Players = [new ScoutedPlayer { Id = 10, Name = "One" }, new ScoutedPlayer { Id = 11, Name = "Two" }]
        });
        _editor.GetMenuAsync(Arg.Any<int>(), PlayerMenuAction.AssignScout, Arg.Any<CancellationToken>()).Returns(AnyScoutMenu());

        // By default the game shows each player being scouted once his scout is sent.
        _editor.RunMenuEntryAsync(Arg.Any<int>(), PlayerMenuAction.AssignScout, Arg.Any<IReadOnlyList<int>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<ScoutedPlayer?>(Scouted(call.ArgAt<int>(0))));
    }

    private static ScoutedPlayer Scouted(int id)
    {
        return new ScoutedPlayer { Id = id, Name = $"Player {id}", IsBeingScouted = true };
    }

    [Fact]
    public async Task Cancelled_before_the_first_player_it_cancels_and_sends_nothing()
    {
        using var client = new CancellationTokenSource();
        TwoPlayers();
        _scouting.GetBudgetAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            client.Cancel();
            return new ScoutingBudget();
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => _editing.ScoutTeamAsync(1, null, ScoutingDuration.OneWeek, expectedPlayers: 2, apply: true, client.Token));

        await _editor.DidNotReceiveWithAnyArgs().RunMenuEntryAsync(default, default, default!);
    }

    [Fact]
    public async Task Cancelled_after_the_first_player_that_one_finishes_and_the_rest_isnt_sent()
    {
        using var client = new CancellationTokenSource();
        TwoPlayers();
        _editor.RunMenuEntryAsync(10, PlayerMenuAction.AssignScout, Arg.Any<IReadOnlyList<int>>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                client.Cancel();
                return Task.FromResult<ScoutedPlayer?>(Scouted(10));
            });

        var change = (await _editing.ScoutTeamAsync(1, null, ScoutingDuration.OneWeek, expectedPlayers: 2, apply: true, client.Token)).Value;

        Assert.Equal(10, Assert.Single(change.Players).PlayerId);
        Assert.Contains("cancelled after 1 of 2", Assert.Single(change.Notes));
        Assert.Equal("1 Done, 1 NotSent", change.Summary);
        await _editor.DidNotReceive().RunMenuEntryAsync(11, Arg.Any<PlayerMenuAction>(), Arg.Any<IReadOnlyList<int>>(), Arg.Any<CancellationToken>());
        await _editor.Received(1).RunMenuEntryAsync(10, PlayerMenuAction.AssignScout, Arg.Any<IReadOnlyList<int>>(), Arg.Is<CancellationToken>(token => !token.CanBeCanceled));
    }

    [Fact]
    public async Task A_game_that_stops_answering_leaves_that_player_unknown_and_the_rest_not_sent()
    {
        TwoPlayers();
        _editor.RunMenuEntryAsync(10, PlayerMenuAction.AssignScout, Arg.Any<IReadOnlyList<int>>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new GameUnavailableException("timeout"));

        var change = (await _editing.ScoutTeamAsync(1, null, ScoutingDuration.OneWeek, expectedPlayers: 2, apply: true)).Value;

        Assert.Equal("1 Unknown, 1 NotSent", change.Summary);
        Assert.Empty(change.Players);
    }

    [Fact]
    public async Task A_game_that_refuses_a_player_counts_him_as_failed_and_the_rest_not_sent()
    {
        TwoPlayers();
        _editor.RunMenuEntryAsync(11, PlayerMenuAction.AssignScout, Arg.Any<IReadOnlyList<int>>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new GameRejectedException("budget spent"));

        var change = (await _editing.ScoutTeamAsync(1, null, ScoutingDuration.OneWeek, expectedPlayers: 2, apply: true)).Value;

        Assert.Equal("1 Done, 1 Failed", change.Summary);
    }

    [Fact]
    public async Task Cancelled_during_the_last_player_it_still_logs_what_was_written()
    {
        using var client = new CancellationTokenSource();
        var logger = new RecordingLogger<ScoutingEditingService>();
        var editing = new ScoutingEditingService(_editor, _scouting, logger);
        TwoPlayers();
        _editor.RunMenuEntryAsync(11, PlayerMenuAction.AssignScout, Arg.Any<IReadOnlyList<int>>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                client.Cancel();
                return Task.FromResult<ScoutedPlayer?>(Scouted(11));
            });

        var change = (await editing.ScoutTeamAsync(1, null, ScoutingDuration.OneWeek, expectedPlayers: 2, apply: true, client.Token)).Value;

        Assert.Equal(2, change.Players.Count(p => p.Applied));
        var (level, message) = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, level);
        Assert.Contains("scout_team was cancelled", message);
    }

    [Fact]
    public async Task A_player_the_game_doesnt_show_being_scouted_after_the_scout_is_sent_is_unknown()
    {
        TwoPlayers();
        _editor.RunMenuEntryAsync(11, PlayerMenuAction.AssignScout, Arg.Any<IReadOnlyList<int>>(), Arg.Any<CancellationToken>())
            .Returns(new ScoutedPlayer { Id = 11, Name = "Two", IsBeingScouted = false });

        var change = (await _editing.ScoutTeamAsync(1, null, ScoutingDuration.OneWeek, expectedPlayers: 2, apply: true)).Value;

        Assert.Equal("1 Done, 1 Unknown", change.Summary);
        Assert.True(change.Players.Single(p => p.PlayerId == 11).Unconfirmed);
        Assert.Contains(change.Notes, note => note.Contains("Two") && note.Contains("get_scouting"));
    }

    [Fact]
    public async Task A_player_the_game_cant_find_after_the_scout_is_sent_is_unknown()
    {
        TwoPlayers();
        _editor.RunMenuEntryAsync(10, PlayerMenuAction.AssignScout, Arg.Any<IReadOnlyList<int>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ScoutedPlayer?>(null));

        var change = (await _editing.ScoutTeamAsync(1, null, ScoutingDuration.OneWeek, expectedPlayers: 2, apply: true)).Value;

        Assert.Equal("1 Done, 1 Unknown", change.Summary);
    }

    // Any scout, with the ten durations in the game's order.
    private static List<MenuEntry>? AnyScoutMenu()
    {
        return
        [
            new MenuEntry
            {
                Label = "Any scout",
                Children = Enum.GetValues<ScoutingDuration>().Select(duration => new MenuEntry { Label = duration.ToString(), CanRun = true }).ToList()
            }
        ];
    }
}
