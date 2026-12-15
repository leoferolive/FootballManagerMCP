using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Application.Services;
using FootballManager.Domain.Scouting;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using FootballManager.Application.Exceptions;

namespace FootballManager.Tests;

// Several players added to a shortlist, each through his own menu, as the single-player change does for one.
public class ShortlistPlayersTests
{
    private const string SoonToBeFree = "Soon To Be Free";
    private static readonly Shortlist Default = new() { Name = "Principal", Players = 14, IsDefault = true };
    private static readonly Shortlist Free = new() { Name = SoonToBeFree, Players = 0 };
    private static readonly string[] Durations = ["Indefinidamente", "1 mês", "3 meses", "6 meses", "1 ano"];

    private readonly IScoutingEditorGameClient _editor = Substitute.For<IScoutingEditorGameClient>();
    private readonly IScoutingGameClient _scouting = Substitute.For<IScoutingGameClient>();
    private readonly ScoutingEditingService _editing;

    public ShortlistPlayersTests()
    {
        _editing = new ScoutingEditingService(_editor, _scouting);
        _scouting.GetShortlistsAsync(Arg.Any<CancellationToken>()).Returns([Default, Free]);
        _editor.FindPlayersAsync(Arg.Any<IReadOnlyCollection<int>>(), Arg.Any<CancellationToken>()).Returns(call =>
            call.Arg<IReadOnlyCollection<int>>()
                .Where(id => id < 100)
                .ToDictionary(id => id, id => new ScoutedPlayer { Id = id, Name = $"Player {id}", IsShortlisted = id == 3 }));
        _editor.GetMenuAsync(Arg.Any<int>(), PlayerMenuAction.AddToShortlist, Arg.Any<CancellationToken>()).Returns(Menu(Default.Name, SoonToBeFree));
    }

    [Fact]
    public async Task The_dry_run_plans_each_player_found_and_says_why_the_others_are_left_out()
    {
        _editor.GetMenuAsync(3, PlayerMenuAction.AddToShortlist, Arg.Any<CancellationToken>()).Returns((List<MenuEntry>?)null);

        var changes = (await _editing.ShortlistPlayersAsync([1, 2, 3, 500], SoonToBeFree, ShortlistDuration.Indefinitely, null, apply: false)).Value;

        Assert.Equal([1, 2], changes.Players.Select(player => player.PlayerId));
        Assert.Equal("Adicionar à lista de observação > Soon To Be Free > Indefinidamente", changes.Players[0].Choice);
        Assert.Equal("on a shortlist already", changes.Skipped.Single(skip => skip.PlayerId == 3).Reason);
        Assert.Equal([500], changes.NotFound);
        await _editor.DidNotReceiveWithAnyArgs().RunMenuEntryAsync(default, default, default!);
    }

    [Fact]
    public async Task A_player_whose_menu_leaves_out_the_list_is_skipped_while_the_others_go_ahead()
    {
        _editor.GetMenuAsync(2, PlayerMenuAction.AddToShortlist, Arg.Any<CancellationToken>()).Returns(Menu(Default.Name, "Moneyball"));

        var changes = (await _editing.ShortlistPlayersAsync([1, 2], SoonToBeFree, ShortlistDuration.Indefinitely, null, apply: false)).Value;

        Assert.Equal(1, Assert.Single(changes.Players).PlayerId);
        Assert.Contains("No shortlist called", Assert.Single(changes.Skipped).Reason);
    }

    [Fact]
    public async Task Players_already_on_a_shortlist_are_skipped_not_taken_for_a_wrong_list_name()
    {
        _editor.GetMenuAsync(3, PlayerMenuAction.AddToShortlist, Arg.Any<CancellationToken>()).Returns(Menu(Default.Name, "Moneyball"));

        var result = await _editing.ShortlistPlayersAsync([3], SoonToBeFree, ShortlistDuration.Indefinitely, null, apply: false);

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value.Players);
        Assert.Equal(3, Assert.Single(result.Value.Skipped).PlayerId);
    }

    [Fact]
    public async Task A_shortlist_no_players_menu_offers_is_refused()
    {
        var result = await _editing.ShortlistPlayersAsync([1, 2], "Targets", ShortlistDuration.Indefinitely, null, apply: false);

        Assert.True(result.HasError<ValidationError>(error => error.PropertyName == "shortlist"));
    }

    [Fact]
    public async Task Applying_needs_the_count_the_user_agreed_to()
    {
        var result = await _editing.ShortlistPlayersAsync([1], SoonToBeFree, ShortlistDuration.Indefinitely, expectedPlayers: null, apply: true);

        Assert.True(result.IsFailed);
        await _editor.DidNotReceiveWithAnyArgs().FindPlayersAsync(default!);
    }

    [Fact]
    public async Task More_than_fifty_players_are_refused()
    {
        var ids = Enumerable.Range(1, ScoutingEditingService.MaxPlayersShortlisted + 1).ToList();

        Assert.True((await _editing.ShortlistPlayersAsync(ids, SoonToBeFree, ShortlistDuration.Indefinitely, null, apply: false)).IsFailed);
    }

    [Fact]
    public async Task Nothing_is_sent_when_the_plan_no_longer_has_the_agreed_count()
    {
        var result = await _editing.ShortlistPlayersAsync([1, 2], SoonToBeFree, ShortlistDuration.Indefinitely, expectedPlayers: 3, apply: true);

        Assert.True(result.HasError<ValidationError>(error => error.PropertyName == "expectedPlayers"));
        await _editor.DidNotReceiveWithAnyArgs().RunMenuEntryAsync(default, default, default!);
    }

    [Fact]
    public async Task Applying_adds_each_planned_player_with_the_list_and_duration_asked()
    {
        _editor.RunMenuEntryAsync(Arg.Any<int>(), PlayerMenuAction.AddToShortlist, Arg.Any<IReadOnlyList<int>>(), Arg.Any<CancellationToken>())
            .Returns(call => new ScoutedPlayer { Id = call.ArgAt<int>(0), Name = "after", IsShortlisted = true });

        var changes = (await _editing.ShortlistPlayersAsync([1, 2], SoonToBeFree, ShortlistDuration.SixMonths, expectedPlayers: 2, apply: true)).Value;

        Assert.All(changes.Players, player => Assert.True(player.Applied && player.IsShortlisted == true));
        await _editor.Received(2).RunMenuEntryAsync(
            Arg.Any<int>(), PlayerMenuAction.AddToShortlist, Arg.Is<IReadOnlyList<int>>(path => path.SequenceEqual(new[] { 0, 1, 3 })), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task The_run_stops_at_the_first_refusal_and_keeps_those_already_added()
    {
        _editor.RunMenuEntryAsync(1, PlayerMenuAction.AddToShortlist, Arg.Any<IReadOnlyList<int>>(), Arg.Any<CancellationToken>())
            .Returns(new ScoutedPlayer { Id = 1, Name = "after", IsShortlisted = true });
        _editor.RunMenuEntryAsync(2, PlayerMenuAction.AddToShortlist, Arg.Any<IReadOnlyList<int>>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new GameRejectedException("Not now."));

        var changes = (await _editing.ShortlistPlayersAsync([1, 2, 4], SoonToBeFree, ShortlistDuration.Indefinitely, expectedPlayers: 3, apply: true)).Value;

        Assert.Equal([1], changes.Players.Select(player => player.PlayerId));
        Assert.Contains("2 players weren't shortlisted", Assert.Single(changes.Notes));
        await _editor.DidNotReceive().RunMenuEntryAsync(4, Arg.Any<PlayerMenuAction>(), Arg.Any<IReadOnlyList<int>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_player_the_game_does_not_show_shortlisted_afterwards_is_unconfirmed()
    {
        _editor.RunMenuEntryAsync(Arg.Any<int>(), PlayerMenuAction.AddToShortlist, Arg.Any<IReadOnlyList<int>>(), Arg.Any<CancellationToken>())
            .Returns(call => new ScoutedPlayer { Id = call.ArgAt<int>(0), Name = "after", IsShortlisted = call.ArgAt<int>(0) == 1 });

        var changes = (await _editing.ShortlistPlayersAsync([1, 2], SoonToBeFree, ShortlistDuration.Indefinitely, expectedPlayers: 2, apply: true)).Value;

        Assert.Equal("1 Done, 1 Unknown", changes.Summary);
        Assert.True(changes.Players[1].Unconfirmed);
        Assert.Single(changes.Notes);
    }

    [Fact]
    public async Task A_plan_that_differs_from_the_dry_runs_players_is_refused_before_anything_is_sent()
    {
        var result = await _editing.ShortlistPlayersAsync(
            [1, 2], SoonToBeFree, ShortlistDuration.Indefinitely, expectedPlayers: 2, apply: true, planMatches: _ => false);

        Assert.True(result.HasError<PlanChangedError>());
        await _editor.DidNotReceiveWithAnyArgs().RunMenuEntryAsync(default, default, default!);
    }

    [Fact]
    public async Task The_counts_say_what_was_planned_in_a_dry_run()
    {
        var changes = (await _editing.ShortlistPlayersAsync([1, 2], SoonToBeFree, ShortlistDuration.Indefinitely, null, apply: false)).Value;

        Assert.Equal("2 Planned", changes.Summary);
    }

    // As the game builds the menu with several shortlists: the entry lists them, each with its durations.
    private static List<MenuEntry> Menu(params string[] lists)
    {
        return
        [
            new MenuEntry
            {
                Label = "Adicionar à lista de observação",
                Children = lists.Select(list => new MenuEntry
                {
                    Label = list,
                    Children = Durations.Select(label => new MenuEntry { Label = label, CanRun = true }).ToList()
                }).ToList()
            }
        ];
    }
}
