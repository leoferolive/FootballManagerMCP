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
        _scouting.GetPlayersAsync(default, default, default, default!, default, default, default, default, default, default)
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
        await _scouting.Received(1).GetPlayersAsync(ScoutingSource.Search, null, FocusPool.Recommended, Arg.Any<IReadOnlyCollection<FootballManager.Domain.Players.AttributeDefinition>>(), false, false, 0, null, null, Arg.Any<CancellationToken>());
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
        _scouting.GetPlayersAsync(default, default, default, default!, default, default, default, default, default, default)
            .ReturnsForAnyArgs(new ScoutedPlayerPage { Total = 0, Search = null });

        var change = (await _service.RunAsync(new PlayerSearchCriteria(), apply: true)).Value;

        Assert.NotNull(change.After);
        Assert.Same(_held, change.After.Filters);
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
