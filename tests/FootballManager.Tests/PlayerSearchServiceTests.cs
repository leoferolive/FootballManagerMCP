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
    private readonly PlayerSearchService _enabled;
    private PlayerSearchFilters _held = new();

    public PlayerSearchServiceTests()
    {
        _service = new PlayerSearchService(_search, _scouting);
        _enabled = new PlayerSearchService(_search, _scouting) { ConditionWritesVerified = true };
        _search.GetChoicesAsync(Arg.Any<CancellationToken>()).Returns(new PlayerSearchChoices
        {
            Ages = [.. Enumerable.Range(15, 30)],
            Positions = [PitchPosition.GK, PitchPosition.DC, PitchPosition.ST],
            Familiarities = [PositionFamiliarity.Natural, PositionFamiliarity.Accomplished],
            Grades = ["A", "B+", "B", "C"]
        });
        _search.GetConditionNamesAsync(Arg.Any<CancellationToken>())
            .Returns(["Minutos", "Divisão", "Valor Estimado", "Cabeceamentos Ganhos", "Cabeceamentos Ganhos"]);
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

    private static SearchConditionState Minutes(int min, SearchComparison comparison = SearchComparison.AtLeast) => new()
    {
        Name = "Minutos",
        Enabled = true,
        Comparison = comparison,
        Min = min.ToString(),
        Max = "5000",
        Operator = SearchLogicalOperator.And
    };

    private static SearchConditionState Division(string name, SearchLogicalOperator op) => new()
    {
        Name = "Divisão em que Joga",
        Enabled = true,
        Comparison = SearchComparison.Is,
        Value = name,
        Operator = op
    };

    [Fact]
    public async Task A_condition_is_matched_by_name_without_regard_to_case_and_written_as_the_game_does()
    {
        var criteria = new PlayerSearchCriteria { Conditions = [new SearchCondition { Condition = " minutos ", Min = 1000 }] };

        var result = await _service.RunAsync(criteria, apply: false);

        Assert.True(result.IsSuccess);
        Assert.Equal("Minutos", result.Value.Planned.Conditions.Single().Condition);
    }

    [Fact]
    public async Task A_condition_the_editor_does_not_offer_is_refused_with_the_closest_names()
    {
        var result = await _service.RunAsync(
            new PlayerSearchCriteria { Conditions = [new SearchCondition { Condition = "Minut", Min = 1000 }] }, apply: false);

        Assert.Contains("Minutos", Message(result, "conditions[0].condition"));
    }

    [Fact]
    public async Task A_condition_name_the_game_gives_twice_is_ambiguous()
    {
        var result = await _service.RunAsync(
            new PlayerSearchCriteria { Conditions = [new SearchCondition { Condition = "Cabeceamentos Ganhos", Min = 1 }] }, apply: false);

        Assert.Contains("more than one", Message(result, "conditions[0].condition"));
    }

    [Fact]
    public async Task A_condition_needs_a_value()
    {
        var result = await _service.RunAsync(
            new PlayerSearchCriteria { Conditions = [new SearchCondition { Condition = "Minutos" }] }, apply: false);

        Assert.Contains("min, max or values", Message(result, "conditions[0]"));
    }

    [Fact]
    public async Task A_range_that_ends_before_it_starts_or_a_between_without_both_ends_is_refused()
    {
        var result = await _service.RunAsync(new PlayerSearchCriteria
        {
            Conditions =
            [
                new SearchCondition { Condition = "Minutos", Min = 3000, Max = 1000 },
                new SearchCondition { Condition = "Minutos", Min = 1000, Compare = SearchComparison.Between }
            ]
        }, apply: false);

        Assert.Contains("ends before", Message(result, "conditions[0]"));
        Assert.Contains("both min and max", Message(result, "conditions[1]"));
    }

    [Fact]
    public async Task The_dry_run_lists_the_conditions_the_search_holds_without_promising_what_a_run_does_with_them()
    {
        _held = new PlayerSearchFilters { Conditions = [Minutes(2000), Division("Serie C", SearchLogicalOperator.And)] };

        var change = (await _service.RunAsync(
            new PlayerSearchCriteria { Conditions = [new SearchCondition { Condition = "Minutos", Min = 1000 }] }, apply: false)).Value;

        var note = Assert.Single(change.Notes);
        Assert.Contains("added by hand", note);
        Assert.Contains("hasn't been verified", note);
        Assert.Contains("Minutos", note);
        Assert.Contains("Serie C", note);
        Assert.DoesNotContain("replaces", note);
    }

    [Fact]
    public async Task A_run_without_conditions_notes_the_users_conditions_and_does_not_expect_any_after()
    {
        _held = new PlayerSearchFilters { Conditions = [Minutes(2000)] };

        var change = (await _service.RunAsync(new PlayerSearchCriteria { MinAge = 18 }, apply: true)).Value;

        Assert.Contains(change.Notes, n => n.Contains("added by hand") && n.Contains("Minutos"));
        Assert.DoesNotContain(change.Notes, n => n.Contains("0 were expected") || n.Contains("were expected"));
    }

    [Fact]
    public async Task Applying_with_keepExistingConditions_alone_is_refused_while_writes_are_not_verified()
    {
        var result = await _service.RunAsync(new PlayerSearchCriteria { KeepExistingConditions = true }, apply: true);

        Assert.Contains("not verified", Message(result, "conditions"));
        await _search.DidNotReceiveWithAnyArgs().RunAsync(default!, default!, default);
    }

    [Fact]
    public async Task The_condition_names_are_only_read_when_conditions_are_asked_for()
    {
        await _service.RunAsync(new PlayerSearchCriteria { MinAge = 18 }, apply: false);

        await _search.DidNotReceiveWithAnyArgs().GetConditionNamesAsync(default);
    }

    [Fact]
    public async Task A_held_condition_with_a_longer_editor_name_matches_the_condition_asked_for()
    {
        _search.RunAsync(default!, default!, default).ReturnsForAnyArgs(_ =>
        {
            _held = new PlayerSearchFilters { Conditions = [Division("Serie C", SearchLogicalOperator.And)] };
            return Task.CompletedTask;
        });

        var change = (await _enabled.RunAsync(
            new PlayerSearchCriteria { Conditions = [new SearchCondition { Condition = "Divisão", Values = ["Serie C"] }] }, apply: true)).Value;

        Assert.Equal("Done", Assert.Single(change.Steps!).Status);
    }

    [Fact]
    public async Task A_held_condition_of_another_name_fails_its_step()
    {
        _search.RunAsync(default!, default!, default).ReturnsForAnyArgs(_ =>
        {
            _held = new PlayerSearchFilters { Conditions = [Minutes(1000)] };
            return Task.CompletedTask;
        });

        var change = (await _enabled.RunAsync(
            new PlayerSearchCriteria { Conditions = [new SearchCondition { Condition = "Divisão", Values = ["Minutos"] }] }, apply: true)).Value;

        Assert.Equal("Failed", Assert.Single(change.Steps!).Status);
    }

    [Fact]
    public async Task Each_condition_row_is_reported_done_or_failed_by_what_the_game_holds_after_when_writes_are_enabled()
    {
        _search.RunAsync(default!, default!, default).ReturnsForAnyArgs(_ =>
        {
            _held = new PlayerSearchFilters
            {
                Conditions = [Minutes(1000), Division("Serie C", SearchLogicalOperator.And), Division("Serie A", SearchLogicalOperator.Or)]
            };
            return Task.CompletedTask;
        });
        var criteria = new PlayerSearchCriteria
        {
            Conditions =
            [
                new SearchCondition { Condition = "Minutos", Min = 1000 },
                new SearchCondition { Condition = "Divisão", Values = ["Serie C", "Serie B"] }
            ]
        };

        var change = (await _enabled.RunAsync(criteria, apply: true)).Value;

        Assert.Equal(["Done", "Done", "Failed"], change.Steps!.Select(s => s.Status));
        Assert.Contains("Serie B", change.Steps![2].Description);
        Assert.Contains("Serie A", change.Steps![2].Detail);
        Assert.Empty(change.Notes);
    }

    [Fact]
    public async Task Conditions_the_game_does_not_hold_after_the_run_are_failed_and_noted()
    {
        var criteria = new PlayerSearchCriteria { Conditions = [new SearchCondition { Condition = "Minutos", Min = 1000 }] };

        var change = (await _enabled.RunAsync(criteria, apply: true)).Value;

        Assert.Equal("Failed", Assert.Single(change.Steps!).Status);
        Assert.Contains(change.Notes, n => n.Contains("conditions"));
    }

    [Fact]
    public async Task A_run_that_keeps_conditions_expects_them_before_the_new_ones()
    {
        _held = new PlayerSearchFilters { Conditions = [Minutes(2000)] };
        _search.RunAsync(default!, default!, default).ReturnsForAnyArgs(_ =>
        {
            _held = new PlayerSearchFilters { Conditions = [Minutes(2000), Division("Serie C", SearchLogicalOperator.And)] };
            return Task.CompletedTask;
        });

        var change = (await _enabled.RunAsync(new PlayerSearchCriteria
        {
            KeepExistingConditions = true,
            Conditions = [new SearchCondition { Condition = "Divisão", Values = ["Serie C"] }]
        }, apply: true)).Value;

        Assert.Equal("Done", Assert.Single(change.Steps!).Status);
        Assert.Contains("added by hand", Assert.Single(change.Notes));
    }

    [Fact]
    public async Task Applying_conditions_is_refused_while_their_writes_are_not_verified_and_nothing_is_sent()
    {
        var result = await _service.RunAsync(
            new PlayerSearchCriteria { Conditions = [new SearchCondition { Condition = "Minutos", Min = 1000 }] }, apply: true);

        Assert.Contains("not verified", Message(result, "conditions"));
        await _search.DidNotReceiveWithAnyArgs().RunAsync(default!, default!, default);
    }
}
