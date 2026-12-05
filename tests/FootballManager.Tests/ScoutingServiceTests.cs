using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Application.Services;
using FootballManager.Domain.Scouting;
using FootballManager.Domain.Tactics;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace FootballManager.Tests;

public class ScoutingServiceTests
{
    private readonly IScoutingGameClient _game = Substitute.For<IScoutingGameClient>();
    private readonly IPlayerSearchGameClient _search = Substitute.For<IPlayerSearchGameClient>();
    private readonly ScoutingService _service;

    public ScoutingServiceTests()
    {
        _service = new ScoutingService(_game, _search);
        _game.GetFocusesAsync(Arg.Any<CancellationToken>()).Returns([new RecruitmentFocus { Id = 4, Name = "Wingers" }]);
        Page();
    }

    private void Page(PlayerSearchStatus? search = null, params ScoutedPlayer[] players)
    {
        _game.GetPlayersAsync(default, default, default, default!, default, default, default, default, default, default)
            .ReturnsForAnyArgs(new ScoutedPlayerPage { Players = [.. players], Total = players.Length, Search = search });
    }

    private static ScoutedPlayer Player(string name, int? grade, int? ability = null)
    {
        return new ScoutedPlayer { Id = name[0], Name = name, Grade = grade, CurrentAbility = ability };
    }

    [Fact]
    public async Task The_focus_source_needs_a_focus_id()
    {
        var result = await _service.GetPlayersAsync(ScoutingSource.Focus);

        Assert.Equal("focusId", Assert.IsType<ValidationError>(result.Errors.Single()).PropertyName);
    }

    [Theory]
    [InlineData(ScoutingSource.Recommendations)]
    [InlineData(ScoutingSource.Shortlist)]
    [InlineData(ScoutingSource.Search)]
    public async Task A_focus_id_goes_only_with_the_focus_source(ScoutingSource source)
    {
        var result = await _service.GetPlayersAsync(source, focusId: 4);

        Assert.Contains("only goes with the focus source", Assert.IsType<ValidationError>(result.Errors.Single()).ErrorMessages.Single());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(ScoutingService.MaxLimit + 1)]
    public async Task A_limit_out_of_range_is_refused(int limit)
    {
        var result = await _service.GetPlayersAsync(limit: limit);

        Assert.Equal("limit", Assert.IsType<ValidationError>(result.Errors.Single()).PropertyName);
        await _game.DidNotReceiveWithAnyArgs().GetPlayersAsync(default, default, default, default!, default, default, default, default, default, default);
    }

    [Fact]
    public async Task An_unknown_focus_is_refused_and_the_clubs_focuses_are_listed()
    {
        var result = await _service.GetPlayersAsync(ScoutingSource.Focus, focusId: 9);

        var message = Assert.IsType<ValidationError>(result.Errors.Single()).ErrorMessages.Single();
        Assert.Contains("No recruitment focus with id 9", message);
        Assert.Contains("Wingers (id 4)", message);
    }

    [Fact]
    public async Task A_club_without_focuses_says_none()
    {
        _game.GetFocusesAsync(Arg.Any<CancellationToken>()).Returns([]);

        var result = await _service.GetPlayersAsync(ScoutingSource.Focus, focusId: 9);

        Assert.Contains("none", Assert.IsType<ValidationError>(result.Errors.Single()).ErrorMessages.Single());
    }

    [Fact]
    public async Task A_focus_the_game_still_shows_as_removed_is_refused()
    {
        _game.GetFocusesAsync(Arg.Any<CancellationToken>()).Returns([new RecruitmentFocus { Id = 4, Name = "Old", ShowsRemovedFocus = true }]);

        var result = await _service.GetPlayersAsync(ScoutingSource.Focus, focusId: 4);

        Assert.Contains("removed focus 'Old'", Assert.IsType<ValidationError>(result.Errors.Single()).ErrorMessages.Single());
        await _game.DidNotReceiveWithAnyArgs().GetPlayersAsync(default, default, default, default!, default, default, default, default, default, default);
    }

    [Fact]
    public async Task Players_come_best_graded_first_ungraded_last_and_ties_keep_the_games_order()
    {
        Page(null, Player("Anon", null), Player("Low", 5), Player("FirstTie", 9), Player("SecondTie", 9));

        var list = (await _service.GetPlayersAsync()).Value;

        Assert.Equal(["FirstTie", "SecondTie", "Low", "Anon"], list.Players.Select(p => p.Name));
        Assert.Equal(4, list.Total);
    }

    [Fact]
    public async Task The_limit_cuts_the_sorted_list_for_a_short_source()
    {
        Page(null, Player("Low", 1), Player("High", 9), Player("Mid", 5));

        var list = (await _service.GetPlayersAsync(ScoutingSource.Shortlist, limit: 2)).Value;

        Assert.Equal(["High", "Mid"], list.Players.Select(p => p.Name));
        await _game.Received(1).GetPlayersAsync(ScoutingSource.Shortlist, null, FocusPool.Recommended, Arg.Any<IReadOnlyCollection<FootballManager.Domain.Players.AttributeDefinition>>(), false, false, null, null, null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task The_search_is_read_a_page_at_a_time_with_a_default_size_and_its_filters_added()
    {
        var filters = new PlayerSearchFilters { QuickFilters = [SearchQuickFilter.Goalkeepers] };
        _search.GetFiltersAsync(Arg.Any<CancellationToken>()).Returns(filters);
        Page(new PlayerSearchStatus { Status = "done" });

        var list = (await _service.GetPlayersAsync(ScoutingSource.Search)).Value;

        Assert.Same(filters, list.Search!.Filters);
        Assert.Null(list.Focus);
        Assert.Null(list.Pool);
        await _game.Received(1).GetPlayersAsync(ScoutingSource.Search, null, FocusPool.Recommended, Arg.Any<IReadOnlyCollection<FootballManager.Domain.Players.AttributeDefinition>>(), false, false, ScoutingService.DefaultSearchLimit, null, null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_focus_is_returned_with_its_pool()
    {
        var list = (await _service.GetPlayersAsync(ScoutingSource.Focus, focusId: 4, pool: FocusPool.NearMiss)).Value;

        Assert.Equal("Wingers", list.Focus!.Name);
        Assert.Equal(FocusPool.NearMiss, list.Pool);
    }

    [Fact]
    public async Task Attributes_are_asked_for_only_when_requested_and_hidden_ones_only_with_the_hidden_flag()
    {
        await _service.GetPlayersAsync(includeAttributes: true);
        await _game.Received(1).GetPlayersAsync(
            Arg.Any<ScoutingSource>(), null, Arg.Any<FocusPool>(),
            Arg.Is<IReadOnlyCollection<FootballManager.Domain.Players.AttributeDefinition>>(a => a.Count > 0 && a.All(d => !d.IsHidden)),
            false, false, null, null, null, Arg.Any<CancellationToken>());

        await _service.GetPlayersAsync(includeHidden: true, includeReport: true);
        await _game.Received(1).GetPlayersAsync(
            Arg.Any<ScoutingSource>(), null, Arg.Any<FocusPool>(),
            Arg.Is<IReadOnlyCollection<FootballManager.Domain.Players.AttributeDefinition>>(a => a.Count > 0 && a.All(d => d.IsHidden)),
            true, true, null, null, null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Masked_hidden_values_are_flagged_only_when_players_were_returned()
    {
        Page(null, Player("A", 1));
        Assert.True((await _service.GetPlayersAsync(includeHidden: true)).Value.HiddenDataMasked);

        Page(null, Player("A", 1, ability: 100));
        Assert.False((await _service.GetPlayersAsync(includeHidden: true)).Value.HiddenDataMasked);

        Page();
        Assert.False((await _service.GetPlayersAsync(includeHidden: true)).Value.HiddenDataMasked);
        Assert.False((await _service.GetPlayersAsync()).Value.HiddenDataMasked);
    }

    [Fact]
    public async Task The_overview_passes_through_and_an_unavailable_game_is_reported()
    {
        var overview = new ScoutingOverview();
        _game.GetOverviewAsync(Arg.Any<CancellationToken>()).Returns(overview);
        Assert.Same(overview, (await _service.GetOverviewAsync()).Value);

        _game.GetOverviewAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new GameUnavailableException("down"));
        Assert.IsType<GameUnavailableError>((await _service.GetOverviewAsync()).Errors.Single());
    }

    [Fact]
    public async Task A_game_that_is_down_is_reported_as_unavailable_for_the_players()
    {
        _game.GetPlayersAsync(default, default, default, default!, default, default, default, default, default, default).ThrowsAsyncForAnyArgs(new GameUnavailableException("down"));

        Assert.IsType<GameUnavailableError>((await _service.GetPlayersAsync()).Errors.Single());
    }
}
