using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Application.Services;
using FootballManager.Domain.Scouting;
using FootballManager.Domain.Tactics;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace FootballManager.Tests;

public class PlayerSearchServiceTests
{
    private readonly IPlayerSearchGameClient _search = Substitute.For<IPlayerSearchGameClient>();
    private readonly IScoutingGameClient _scouting = Substitute.For<IScoutingGameClient>();
    private readonly PlayerSearchService _service;
    private PlayerSearchFilters _held = new();

    public PlayerSearchServiceTests()
    {
        _service = new PlayerSearchService(_search, _scouting);
        _search.GetChoicesAsync(Arg.Any<CancellationToken>()).Returns(new PlayerSearchChoices
        {
            Ages = [.. Enumerable.Range(15, 30)],
            Positions = [PitchPosition.GK, PitchPosition.DC, PitchPosition.ST],
            Familiarities = [PositionFamiliarity.Natural, PositionFamiliarity.Accomplished],
            Grades = ["A", "B+", "B", "C"]
        });
        _search.GetFiltersAsync(Arg.Any<CancellationToken>()).Returns(_ => _held);
        _scouting.GetPlayersAsync(default, default, default, default!, default, default, default, default)
            .ReturnsForAnyArgs(_ => new ScoutedPlayerPage { Total = 37, Search = new PlayerSearchStatus { Status = "done" } });
    }

    private static string Message(FluentResults.Result<PlayerSearchChange> result, string property)
    {
        return string.Concat(result.Errors.OfType<ValidationError>().Where(e => e.PropertyName == property).SelectMany(e => e.ErrorMessages));
    }

    [Fact]
    public async Task The_dry_run_reads_the_screen_and_changes_nothing()
    {
        _held = new PlayerSearchFilters { QuickFilters = [SearchQuickFilter.HomeGrown] };

        var change = (await _service.RunAsync(new PlayerSearchCriteria { MinAge = 18 }, apply: false)).Value;

        Assert.False(change.Applied);
        Assert.Equal([SearchQuickFilter.HomeGrown], change.Before.QuickFilters);
        Assert.Equal(18, change.Planned.MinAge);
        Assert.Null(change.After);
        await _search.DidNotReceiveWithAnyArgs().RunAsync(default!, default!, default);
    }

    [Theory]
    [InlineData(14, null)]
    [InlineData(null, 45)]
    public async Task An_age_the_search_does_not_offer_is_refused(int? min, int? max)
    {
        var result = await _service.RunAsync(new PlayerSearchCriteria { MinAge = min, MaxAge = max }, apply: true);

        Assert.True(result.IsFailed);
        Assert.Contains("15 to 44", Message(result, min is null ? "maxAge" : "minAge"));
        await _search.DidNotReceiveWithAnyArgs().RunAsync(default!, default!, default);
    }

    [Fact]
    public async Task An_age_range_that_ends_before_it_starts_is_refused()
    {
        var result = await _service.RunAsync(new PlayerSearchCriteria { MinAge = 30, MaxAge = 20 }, apply: false);

        Assert.Contains("ends before", Message(result, "maxAge"));
    }

    [Fact]
    public async Task A_position_the_search_does_not_take_is_refused_and_the_ones_it_takes_are_listed()
    {
        var result = await _service.RunAsync(new PlayerSearchCriteria { Positions = [PitchPosition.AMC] }, apply: false);

        var message = Message(result, "positions");
        Assert.Contains("AMC", message);
        Assert.Contains("GK, DC, ST", message);
    }

    [Fact]
    public async Task A_familiarity_needs_positions()
    {
        var result = await _service.RunAsync(new PlayerSearchCriteria { PositionFamiliarity = PositionFamiliarity.Natural }, apply: false);

        Assert.Contains("goes with positions", Message(result, "positionFamiliarity"));
    }

    [Fact]
    public async Task A_familiarity_the_search_does_not_take_is_refused()
    {
        var result = await _service.RunAsync(
            new PlayerSearchCriteria { Positions = [PitchPosition.DC], PositionFamiliarity = PositionFamiliarity.Unable }, apply: false);

        Assert.Contains("Natural, Accomplished", Message(result, "positionFamiliarity"));
    }

    [Fact]
    public async Task A_grade_is_matched_without_regard_to_case_and_written_as_the_game_does()
    {
        var criteria = new PlayerSearchCriteria { MinScoutingGrade = " b+ " };

        var result = await _service.RunAsync(criteria, apply: false);

        Assert.True(result.IsSuccess);
        Assert.Equal("B+", result.Value.Planned.MinScoutingGrade);
    }

    [Fact]
    public async Task A_grade_the_scouts_do_not_use_is_refused()
    {
        var result = await _service.RunAsync(new PlayerSearchCriteria { MinScoutingGrade = "Z" }, apply: false);

        Assert.Contains("A, B+, B, C", Message(result, "minScoutingGrade"));
    }

    [Fact]
    public async Task An_interest_level_does_not_go_with_an_interest_that_is_not_considered()
    {
        var result = await _service.RunAsync(
            new PlayerSearchCriteria { InterestType = SearchInterestType.NotConsidered, InterestLevel = SearchInterestLevel.Interested }, apply: false);

        Assert.Contains("only goes with", Message(result, "interestLevel"));
    }

    [Fact]
    public async Task Every_problem_is_reported_at_once()
    {
        var result = await _service.RunAsync(
            new PlayerSearchCriteria { MinAge = 10, Positions = [PitchPosition.AMC], MinScoutingGrade = "Z" }, apply: false);

        Assert.Equal(3, result.Errors.Count);
    }

    [Fact]
    public async Task A_run_sends_the_criteria_with_what_the_screen_held_then_reads_the_results_and_filters_back()
    {
        _held = new PlayerSearchFilters { QuickFilters = [SearchQuickFilter.Unhappy] };
        var criteria = new PlayerSearchCriteria { QuickFilters = [SearchQuickFilter.Unhappy], MinAge = 18, MaxAge = 23 };
        _search.RunAsync(criteria, Arg.Any<PlayerSearchFilters>(), Arg.Any<CancellationToken>()).Returns(_ =>
        {
            _held = new PlayerSearchFilters
            {
                QuickFilters = [SearchQuickFilter.Unhappy],
                Rules = [new SearchRule { Kind = SearchRuleKind.Age }]
            };
            return Task.CompletedTask;
        });

        var change = (await _service.RunAsync(criteria, apply: true)).Value;

        Assert.True(change.Applied);
        Assert.Equal(37, change.Total);
        Assert.Equal([SearchRuleKind.Age], change.After!.Filters!.Rules.Select(r => r.Kind));
        Assert.Equal([SearchQuickFilter.Unhappy], change.Before.QuickFilters);
        Assert.Empty(change.Notes);
        await _search.Received(1).RunAsync(criteria, Arg.Is<PlayerSearchFilters>(f => f.QuickFilters.Count == 1), Arg.Any<CancellationToken>());
        await _scouting.Received(1).GetPlayersAsync(ScoutingSource.Search, null, FocusPool.Recommended, Arg.Any<IReadOnlyCollection<FootballManager.Domain.Players.AttributeDefinition>>(), false, false, 0, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_step_the_game_quietly_left_out_is_noted()
    {
        _search.RunAsync(default!, default!, default).ReturnsForAnyArgs(_ =>
        {
            _held = new PlayerSearchFilters
            {
                QuickFilters = [],
                InterestType = SearchInterestType.TransferOnly,
                InterestLevel = SearchInterestLevel.Doubtful
            };
            return Task.CompletedTask;
        });
        var criteria = new PlayerSearchCriteria
        {
            QuickFilters = [SearchQuickFilter.HomeGrown],
            MinAge = 18,
            Positions = [PitchPosition.ST],
            InterestType = SearchInterestType.LoanOnly,
            InterestLevel = SearchInterestLevel.Interested
        };

        var notes = (await _service.RunAsync(criteria, apply: true)).Value.Notes;

        Assert.Equal(4, notes.Count);
        Assert.Contains(notes, n => n.Contains("quick filters") && n.Contains("none"));
        Assert.Contains(notes, n => n.Contains("rules") && n.Contains("none"));
        Assert.Contains(notes, n => n.Contains("kept the interest at TransferOnly"));
        Assert.Contains(notes, n => n.Contains("interest level at Doubtful"));
    }

    [Fact]
    public async Task A_search_the_game_did_not_report_back_still_returns_the_filters()
    {
        _scouting.GetPlayersAsync(default, default, default, default!, default, default, default, default)
            .ReturnsForAnyArgs(new ScoutedPlayerPage { Total = 0, Search = null });

        var change = (await _service.RunAsync(new PlayerSearchCriteria(), apply: true)).Value;

        Assert.NotNull(change.After);
        Assert.NotNull(change.After.Filters);
    }

    [Fact]
    public async Task A_game_that_is_down_is_reported_as_unavailable()
    {
        _search.GetChoicesAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new GameUnavailableException("down"));

        Assert.IsType<GameUnavailableError>((await _service.RunAsync(new PlayerSearchCriteria(), apply: false)).Errors.Single());
    }

    [Fact]
    public async Task A_game_that_rejects_the_run_is_reported_as_a_validation_error()
    {
        _search.RunAsync(default!, default!, default).ThrowsAsyncForAnyArgs(new GameRejectedException("screen closed"));

        var result = await _service.RunAsync(new PlayerSearchCriteria(), apply: true);

        Assert.Equal("game", Assert.IsType<ValidationError>(result.Errors.Single()).PropertyName);
    }
}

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
        _game.GetPlayersAsync(default, default, default, default!, default, default, default, default)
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
        await _game.DidNotReceiveWithAnyArgs().GetPlayersAsync(default, default, default, default!, default, default, default, default);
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
        await _game.DidNotReceiveWithAnyArgs().GetPlayersAsync(default, default, default, default!, default, default, default, default);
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
        await _game.Received(1).GetPlayersAsync(ScoutingSource.Shortlist, null, FocusPool.Recommended, Arg.Any<IReadOnlyCollection<FootballManager.Domain.Players.AttributeDefinition>>(), false, false, null, Arg.Any<CancellationToken>());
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
        await _game.Received(1).GetPlayersAsync(ScoutingSource.Search, null, FocusPool.Recommended, Arg.Any<IReadOnlyCollection<FootballManager.Domain.Players.AttributeDefinition>>(), false, false, ScoutingService.DefaultSearchLimit, Arg.Any<CancellationToken>());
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
            false, false, null, Arg.Any<CancellationToken>());

        await _service.GetPlayersAsync(includeHidden: true, includeReport: true);
        await _game.Received(1).GetPlayersAsync(
            Arg.Any<ScoutingSource>(), null, Arg.Any<FocusPool>(),
            Arg.Is<IReadOnlyCollection<FootballManager.Domain.Players.AttributeDefinition>>(a => a.Count > 0 && a.All(d => d.IsHidden)),
            true, true, null, Arg.Any<CancellationToken>());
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
        _game.GetPlayersAsync(default, default, default, default!, default, default, default, default).ThrowsAsyncForAnyArgs(new GameUnavailableException("down"));

        Assert.IsType<GameUnavailableError>((await _service.GetPlayersAsync()).Errors.Single());
    }
}
