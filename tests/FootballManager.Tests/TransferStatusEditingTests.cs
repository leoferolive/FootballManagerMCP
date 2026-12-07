using System.Runtime.CompilerServices;
using System.Text.Json;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Application.Services;
using FootballManager.Domain.Scouting;
using FootballManager.Domain.Transfers;
using FootballManager.Infrastructure.Dtos.Scouting;
using FootballManager.Infrastructure.Mappings;
using Mapster;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace FootballManager.Tests;

// set_transfer_status (#21): the menu of PersonSetPlayersTransferStatus as read live (Fixtures/Transfers/set-status-menu.json).
public class TransferStatusEditingTests
{
    private readonly IScoutingEditorGameClient _editor = Substitute.For<IScoutingEditorGameClient>();
    private readonly TransferStatusEditingService _service;

    public TransferStatusEditingTests()
    {
        MapsterSetup.Ensure();
        _service = new TransferStatusEditingService(_editor);
    }

    private static List<MenuEntry> LiveMenu([CallerFilePath] string source = "")
    {
        var path = Path.Combine(Path.GetDirectoryName(source)!, "Fixtures", "Transfers", "set-status-menu.json");
        var dto = JsonSerializer.Deserialize<BridgeMenuDto>(JsonDocument.Parse(File.ReadAllText(path)).RootElement.GetProperty("values"))!;

        return dto.Items.BuildAdapter().AddParameters(MappingConfig.DoActionEventParameter, 44).AdaptToType<List<MenuEntry>>();
    }

    private static PlayerTransferStatuses Statuses(int transfer, int loan) =>
        new(new TransferStatusInfo { Category = transfer }, new TransferStatusInfo { Category = loan });

    private readonly HashSet<int> _known = [];

    private void Squad(int id, PlayerTransferStatuses now, params PlayerTransferStatuses[] afterwards)
    {
        _known.Add(id);
        _editor.FindPlayersAsync(Arg.Any<IReadOnlyCollection<int>>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<IReadOnlyCollection<int>>().Where(_known.Contains)
                .ToDictionary(i => i, i => new ScoutedPlayer { Id = i, Name = $"Player {i}" }));
        _editor.GetMenuAsync(id, PlayerMenuAction.SetTransferStatus, Arg.Any<CancellationToken>()).Returns(LiveMenu());
        _editor.GetTransferStatusesAsync(id, Arg.Any<CancellationToken>()).Returns(now, afterwards);
    }

    [Fact]
    public void The_live_menu_is_the_expected_one_and_only_the_two_status_groups_may_be_sent()
    {
        var menu = LiveMenu();

        Assert.True(TransferStatusMenu.IsExpected(menu));
        Assert.Equal("Situação de Transferência > Na lista de transferências", PlayerMenus.Label(menu, TransferStatusMenu.PathOf(TransferListing.Listed)));
        Assert.Equal("Empréstimo > Indisponível para empréstimo", PlayerMenus.Label(menu, TransferStatusMenu.PathOf(LoanListing.Unavailable)));

        // Every entry of the menu but those five: the panel, the groups, and the 13 offer options (some accept offers by themselves).
        var allowed = new List<List<int>>();

        for (var top = 0; top < menu.Count; top++)
        {
            foreach (var child in Enumerable.Range(0, Math.Max(menu[top].Children.Count, 1)))
            {
                List<int> path = menu[top].Children.Count == 0 ? [top] : [top, child];

                if (TransferStatusMenu.IsAllowed(path))
                {
                    allowed.Add(path);
                }
            }
        }

        Assert.Equal(5, allowed.Count);
        Assert.All(allowed, path => Assert.Contains(path[0], new[] { 1, 2 }));
        Assert.False(TransferStatusMenu.IsAllowed([3, 1]));
        Assert.False(TransferStatusMenu.IsAllowed([0]));
        Assert.False(TransferStatusMenu.IsAllowed([1]));
    }

    [Fact]
    public void A_menu_with_another_structure_is_refused()
    {
        var menu = LiveMenu();
        menu[3].Children.RemoveAt(0);

        Assert.False(TransferStatusMenu.IsExpected(menu));
    }

    [Fact]
    public async Task Something_must_be_asked_for()
    {
        Assert.True((await _service.SetAsync([1], null, null, null, apply: false)).IsFailed);
    }

    [Fact]
    public async Task An_undefined_listing_value_is_rejected_not_read_as_a_fallback()
    {
        Assert.True((await _service.SetAsync([1], (TransferListing)99, null, null, apply: false)).IsFailed);
        Assert.True((await _service.SetAsync([1], null, (LoanListing)99, null, apply: false)).IsFailed);
    }

    [Fact]
    public async Task Applying_needs_the_count_the_user_agreed_to()
    {
        Assert.True((await _service.SetAsync([1], TransferListing.Listed, null, null, apply: true)).IsFailed);
    }

    [Fact]
    public async Task A_dry_run_plans_the_entries_and_sends_nothing()
    {
        Squad(1, Statuses(2, 0));

        var changes = (await _service.SetAsync([1], TransferListing.Listed, LoanListing.Unavailable, null, apply: false)).Value;

        var player = Assert.Single(changes.Players);
        Assert.Equal(["Situação de Transferência > Na lista de transferências", "Empréstimo > Indisponível para empréstimo"], player.Choices);
        Assert.Equal(0, player.Before!.Loan!.Category);
        Assert.Equal(1, changes.Counts.Planned);
        await _editor.DidNotReceiveWithAnyArgs().RunMenuEntryAsync(default, default, default!);
    }

    [Fact]
    public async Task A_status_he_already_has_is_left_alone()
    {
        Squad(1, Statuses(2, 0));

        var changes = (await _service.SetAsync([1], TransferListing.NotSet, LoanListing.Listed, null, apply: false)).Value;

        Assert.Empty(changes.Players);
        Assert.Contains("already", Assert.Single(changes.Skipped).Reason);
    }

    [Fact]
    public async Task Only_the_status_that_differs_is_sent()
    {
        Squad(1, Statuses(2, 0), Statuses(2, 1));

        var changes = (await _service.SetAsync([1], TransferListing.NotSet, LoanListing.Unavailable, 1, apply: true)).Value;

        await _editor.Received(1).RunMenuEntryAsync(1, PlayerMenuAction.SetTransferStatus,
            Arg.Is<IReadOnlyList<int>>(entry => entry.SequenceEqual(new[] { 2, 2 })), Arg.Any<CancellationToken>());
        await _editor.Received(1).RunMenuEntryAsync(Arg.Any<int>(), Arg.Any<PlayerMenuAction>(), Arg.Any<IReadOnlyList<int>>(), Arg.Any<CancellationToken>());
        Assert.Equal(1, changes.Players.Single().After!.Loan!.Category);
        Assert.Equal("1 Done", changes.Summary);
    }

    [Fact]
    public async Task A_change_the_game_doesnt_show_is_unconfirmed()
    {
        Squad(1, Statuses(2, 0));

        var changes = (await _service.SetAsync([1], TransferListing.Listed, null, 1, apply: true)).Value;

        Assert.True(changes.Players.Single().Unconfirmed);
        Assert.Equal(1, changes.Counts.Unknown);
    }

    [Fact]
    public async Task Nothing_is_sent_when_the_count_or_the_players_differ()
    {
        Squad(1, Statuses(2, 0));

        var wrongCount = await _service.SetAsync([1], TransferListing.Listed, null, 2, apply: true);
        var wrongPlayers = await _service.SetAsync([1], TransferListing.Listed, null, 1, apply: true,
            planMatches: _ => false);

        Assert.True(wrongCount.IsFailed);
        Assert.True(wrongPlayers.HasError<PlanChangedError>());
        await _editor.DidNotReceiveWithAnyArgs().RunMenuEntryAsync(default, default, default!);
    }

    [Fact]
    public async Task A_player_the_game_doesnt_offer_the_menu_for_is_skipped_and_unknown_ids_are_not_found()
    {
        Squad(1, Statuses(2, 0));
        _editor.GetMenuAsync(1, PlayerMenuAction.SetTransferStatus, Arg.Any<CancellationToken>()).Returns((List<MenuEntry>?)null);

        var changes = (await _service.SetAsync([1, 9], TransferListing.Listed, null, null, apply: false)).Value;

        Assert.Contains("club's own", Assert.Single(changes.Skipped).Reason);
        Assert.Equal([9], changes.NotFound);
    }

    [Fact]
    public async Task A_game_that_refuses_stops_the_run()
    {
        Squad(1, Statuses(2, 0));
        _editor.RunMenuEntryAsync(1, PlayerMenuAction.SetTransferStatus, Arg.Any<IReadOnlyList<int>>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new GameRejectedException("no"));

        var changes = (await _service.SetAsync([1], TransferListing.Listed, null, 1, apply: true)).Value;

        Assert.Equal(1, changes.Failed);
        Assert.Empty(changes.Players);
        Assert.Single(changes.Notes);
    }

    [Fact]
    public async Task The_run_stops_at_the_first_player_whose_read_back_doesnt_match()
    {
        // Positional entries: a mismatch may mean a wrong entry went through, so the second player isn't touched.
        Squad(1, Statuses(2, 0));
        Squad(2, Statuses(2, 0), Statuses(0, 0));

        var changes = (await _service.SetAsync([1, 2], TransferListing.Listed, null, 2, apply: true)).Value;

        var only = Assert.Single(changes.Players);
        Assert.True(only.Unconfirmed);
        Assert.Equal(1, changes.NotSent);
        await _editor.DidNotReceive().RunMenuEntryAsync(2, Arg.Any<PlayerMenuAction>(), Arg.Any<IReadOnlyList<int>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_second_step_the_game_refuses_keeps_the_first_and_reads_the_player_back()
    {
        Squad(1, Statuses(2, 0), Statuses(0, 0));
        _editor.RunMenuEntryAsync(1, PlayerMenuAction.SetTransferStatus,
                Arg.Is<IReadOnlyList<int>>(entry => entry.SequenceEqual(new[] { 2, 2 })), Arg.Any<CancellationToken>())
            .ThrowsAsync(new GameRejectedException("no"));

        var changes = (await _service.SetAsync([1], TransferListing.Listed, LoanListing.Unavailable, 1, apply: true)).Value;

        var player = Assert.Single(changes.Players);
        Assert.True(player.Applied);
        Assert.True(player.Unconfirmed);
        Assert.Equal(0, player.After!.Transfer!.Category);
        Assert.Equal(1, changes.Counts.Unknown);
    }

    [Fact]
    public async Task A_refusal_leaves_the_rest_not_sent()
    {
        Squad(1, Statuses(2, 0));
        Squad(2, Statuses(2, 0), Statuses(0, 0));
        _editor.RunMenuEntryAsync(1, PlayerMenuAction.SetTransferStatus, Arg.Any<IReadOnlyList<int>>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new GameRejectedException("no"));

        var changes = (await _service.SetAsync([1, 2], TransferListing.Listed, null, 2, apply: true)).Value;

        Assert.Empty(changes.Players);
        Assert.Equal(1, changes.Failed);
        Assert.Equal(1, changes.NotSent);
    }

    [Fact]
    public async Task A_menu_of_another_shape_skips_the_player()
    {
        Squad(1, Statuses(2, 0));
        var menu = LiveMenu();
        menu[3].Children.RemoveAt(0);
        _editor.GetMenuAsync(1, PlayerMenuAction.SetTransferStatus, Arg.Any<CancellationToken>()).Returns(menu);

        var changes = (await _service.SetAsync([1], TransferListing.Listed, null, null, apply: false)).Value;

        Assert.Contains("isn't the one", Assert.Single(changes.Skipped).Reason);
        Assert.Empty(changes.Players);
    }

    [Fact]
    public void Not_set_must_read_the_same_in_both_groups()
    {
        var menu = LiveMenu();
        menu[2].Children[1].Label = "Other";

        Assert.False(TransferStatusMenu.IsExpected(menu));
    }

    [Fact]
    public async Task A_confirmation_the_game_words_as_a_warning_skips_the_player()
    {
        Squad(1, Statuses(2, 0));
        var menu = LiveMenu();
        menu[1].Children[0].Confirmation = "Not allowed";
        menu[1].Children[0].ConfirmationIsWarning = true;
        _editor.GetMenuAsync(1, PlayerMenuAction.SetTransferStatus, Arg.Any<CancellationToken>()).Returns(menu);

        var changes = (await _service.SetAsync([1], TransferListing.Listed, null, null, apply: false)).Value;

        Assert.Contains("warns", Assert.Single(changes.Skipped).Reason);
    }

    [Fact]
    public async Task A_player_whose_statuses_cant_be_read_is_skipped()
    {
        Squad(1, Statuses(2, 0));
        _editor.GetTransferStatusesAsync(1, Arg.Any<CancellationToken>()).ThrowsAsync(new GameUnavailableException("busy"));

        var changes = (await _service.SetAsync([1], TransferListing.Listed, null, null, apply: false)).Value;

        Assert.Contains("isn't known", Assert.Single(changes.Skipped).Reason);
    }

    [Fact]
    public async Task Cancelling_midway_stops_between_players()
    {
        using var cts = new CancellationTokenSource();
        Squad(1, Statuses(2, 0), Statuses(0, 0));
        Squad(2, Statuses(2, 0), Statuses(0, 0));
        _editor.RunMenuEntryAsync(1, PlayerMenuAction.SetTransferStatus, Arg.Any<IReadOnlyList<int>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                cts.Cancel();
                return Task.FromResult<ScoutedPlayer?>(null);
            });

        var changes = (await _service.SetAsync([1, 2], TransferListing.Listed, null, 2, apply: true, cancellationToken: cts.Token)).Value;

        Assert.Equal(1, Assert.Single(changes.Players).PlayerId);
        Assert.Equal(1, changes.NotSent);
        await _editor.DidNotReceive().RunMenuEntryAsync(2, Arg.Any<PlayerMenuAction>(), Arg.Any<IReadOnlyList<int>>(), Arg.Any<CancellationToken>());
    }
}
