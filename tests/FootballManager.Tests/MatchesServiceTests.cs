using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Application.Services;
using FootballManager.Domain.Database;
using FootballManager.Domain.Matches;
using FootballManager.Domain.Messages;
using FootballManager.Domain.Players;
using FootballManager.Domain.Tactics;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace FootballManager.Tests;

public class MatchesServiceTests
{
    private const int Us = 10;
    private const int Rival = 20;

    private readonly IMatchesGameClient _game = Substitute.For<IMatchesGameClient>();
    private readonly MatchesService _service;

    public MatchesServiceTests()
    {
        _service = new MatchesService(_game);
    }

    private static MatchSummary Match(string date, bool home, int? ours, int? theirs, bool played = true, bool friendly = false)
    {
        var us = new MatchSide { TeamId = Us, TeamName = "Real Vilanova", Goals = ours, ExpectedGoals = ours };
        var them = new MatchSide { TeamId = Rival, TeamName = "Rival", Goals = theirs, ExpectedGoals = theirs };

        return new MatchSummary
        {
            Date = DateOnly.Parse(date),
            IsPlayed = played,
            IsFriendly = friendly,
            TeamId = Us,
            Home = home ? us : them,
            Away = home ? them : us
        };
    }

    private void Fixtures(params MatchSummary[] matches)
    {
        _game.GetFixturesAsync(default).ReturnsForAnyArgs(new TeamFixtures { TeamName = "Real Vilanova", Fixtures = [.. matches] });
    }

    [Fact]
    public async Task The_record_counts_results_from_our_side_whichever_the_venue()
    {
        Fixtures(
            Match("2026-08-01", home: true, 2, 0),
            Match("2026-08-08", home: false, 1, 1),
            Match("2026-08-15", home: false, 0, 3),
            Match("2026-08-22", home: true, 1, 2));

        var matches = (await _service.GetMatchesAsync()).Value;

        Assert.Equal((4, 1, 1, 2, 4, 6), (matches.Overall.Played, matches.Overall.Won, matches.Overall.Drawn, matches.Overall.Lost, matches.Overall.GoalsFor, matches.Overall.GoalsAgainst));
        Assert.Equal((2, 1, 0, 1, 3, 2), (matches.Home.Played, matches.Home.Won, matches.Home.Drawn, matches.Home.Lost, matches.Home.GoalsFor, matches.Home.GoalsAgainst));
        Assert.Equal((2, 0, 1, 1, 1, 4), (matches.Away.Played, matches.Away.Won, matches.Away.Drawn, matches.Away.Lost, matches.Away.GoalsFor, matches.Away.GoalsAgainst));
        Assert.Equal(6, matches.Overall.ExpectedGoalsAgainst);
    }

    [Fact]
    public async Task A_played_match_without_xg_is_not_summed_as_zero_and_the_answer_warns()
    {
        var withoutXg = Match("2026-08-08", home: true, 1, 0);
        withoutXg.Us.ExpectedGoals = null;
        withoutXg.Them.ExpectedGoals = null;
        Fixtures(Match("2026-08-01", home: true, 2, 1), withoutXg);

        var matches = (await _service.GetMatchesAsync()).Value;

        Assert.Equal(2, matches.Overall.Played);
        Assert.Equal(2, matches.Overall.ExpectedGoalsFor);
        Assert.Equal(1, matches.Overall.ExpectedGoalsAgainst);
        Assert.Equal(1, matches.Overall.MatchesWithExpectedGoals);
        Assert.Contains("didn't send xG for 1 of 2 matches", Assert.Single(matches.Warnings));
    }

    [Fact]
    public async Task A_record_with_no_xg_at_all_leaves_it_absent_rather_than_zero()
    {
        var match = Match("2026-08-01", home: true, 2, 1);
        match.Us.ExpectedGoals = null;
        match.Them.ExpectedGoals = null;
        Fixtures(match);

        var matches = (await _service.GetMatchesAsync()).Value;

        Assert.Null(matches.Overall.ExpectedGoalsFor);
        Assert.Null(matches.Overall.ExpectedGoalsAgainst);
        Assert.Equal(1, matches.Overall.Played);
    }

    [Fact]
    public async Task The_fixtures_warnings_reach_the_answer()
    {
        _game.GetFixturesAsync(default).ReturnsForAnyArgs(new TeamFixtures { TeamName = "X", Fixtures = [Match("2026-08-01", home: true, 1, 0)], Warnings = ["left out"] });

        var matches = (await _service.GetMatchesAsync()).Value;

        Assert.Contains("left out", matches.Warnings);
        Assert.Equal(1, matches.Overall.ExpectedGoalsFor);
    }

    [Fact]
    public async Task Friendlies_are_listed_only_when_asked_for_and_never_count_towards_the_record()
    {
        Fixtures(Match("2026-07-20", home: true, 5, 0, friendly: true), Match("2026-08-01", home: true, 1, 0));

        var without = (await _service.GetMatchesAsync()).Value;
        var with = (await _service.GetMatchesAsync(includeFriendlies: true)).Value;

        Assert.Single(without.Played);
        Assert.Equal(2, with.Played.Count);
        Assert.Equal(1, with.Overall.Played);
        Assert.Equal(1, with.Overall.GoalsFor);
    }

    [Fact]
    public async Task Unplayed_matches_are_upcoming_and_outside_the_record()
    {
        Fixtures(Match("2026-08-01", home: true, 1, 0), Match("2026-08-08", home: false, null, null, played: false));

        var matches = (await _service.GetMatchesAsync()).Value;

        Assert.Single(matches.Played);
        Assert.Single(matches.Upcoming);
        Assert.Equal(1, matches.Overall.Played);
        Assert.Equal("Real Vilanova", matches.TeamName);
    }

    [Fact]
    public async Task A_played_match_without_a_score_has_no_outcome_and_is_left_out_of_the_record()
    {
        Fixtures(Match("2026-08-01", home: true, null, null));

        var matches = (await _service.GetMatchesAsync()).Value;

        Assert.Single(matches.Played);
        Assert.Equal(0, matches.Overall.Played);
    }

    [Fact]
    public async Task A_game_that_is_down_is_reported_as_unavailable_for_the_season()
    {
        _game.GetFixturesAsync(default).ThrowsAsyncForAnyArgs(new GameUnavailableException("down"));

        Assert.IsType<GameUnavailableError>((await _service.GetMatchesAsync()).Errors.Single());
    }

    [Theory]
    [InlineData("")]
    [InlineData("11/10/2026")]
    [InlineData("2026-13-01")]
    [InlineData("2026-10-11T10:00")]
    [InlineData("2026-2-3")]
    public async Task A_date_not_written_as_yyyy_mm_dd_is_refused(string date)
    {
        var result = await _service.GetMatchAsync(date);

        Assert.Equal("date", Assert.IsType<ValidationError>(result.Errors.Single()).PropertyName);
        await _game.DidNotReceiveWithAnyArgs().GetMatchAsync(default, default);
    }

    [Fact]
    public async Task A_date_without_a_match_does_not_exist()
    {
        _game.GetMatchAsync(default, default).ReturnsForAnyArgs((MatchDetail?)null);

        Assert.IsType<EntityDoesNotExistError>((await _service.GetMatchAsync("2026-10-11")).Errors.Single());
    }

    [Fact]
    public async Task A_match_is_looked_up_by_its_day()
    {
        var detail = Substitute.For<MatchDetail>();
        _game.GetMatchAsync(new DateOnly(2026, 10, 11), Arg.Any<CancellationToken>()).Returns(detail);

        var result = await _service.GetMatchAsync("2026-10-11");

        Assert.Same(detail, result.Value);
    }

    [Fact]
    public async Task A_game_that_is_down_is_reported_as_unavailable_for_a_match()
    {
        _game.GetMatchAsync(default, default).ThrowsAsyncForAnyArgs(new GameUnavailableException("down"));

        Assert.IsType<GameUnavailableError>((await _service.GetMatchAsync("2026-10-11")).Errors.Single());
    }

    private static MatchSummary In(string competition, MatchSummary match)
    {
        match.Competition = competition;
        return match;
    }

    private void Season()
    {
        Fixtures(
            In("Paulistão", Match("2026-01-10", home: true, 2, 0)),
            In("Paulistão", Match("2026-01-17", home: false, 0, 1)),
            In("Série B", Match("2026-04-10", home: true, 1, 1)),
            In("Copa do Brasil", Match("2026-04-20", home: false, 3, 0)),
            In("Série B", Match("2026-05-01", home: true, 0, 2)),
            In("Série B", Match("2026-05-08", home: false, 0, 0, played: false)),
            In("Copa do Brasil", Match("2026-05-15", home: true, 0, 0, played: false)));
    }

    [Fact]
    public async Task Without_filters_nothing_is_narrowed_and_there_is_no_filtered_record()
    {
        Season();

        var matches = (await _service.GetMatchesAsync()).Value;

        Assert.Equal(5, matches.Played.Count);
        Assert.Equal(2, matches.Upcoming.Count);
        Assert.Null(matches.FilteredRecord);
    }

    [Fact]
    public async Task Last_keeps_the_most_recent_played_and_the_season_record_stays_whole()
    {
        Season();

        var matches = (await _service.GetMatchesAsync(last: 2)).Value;

        Assert.Equal(["2026-04-20", "2026-05-01"], matches.Played.Select(m => m.Date.ToString("yyyy-MM-dd")));
        Assert.Equal(5, matches.Overall.Played);
        Assert.Equal((2, 1, 0, 1), (matches.FilteredRecord!.Played, matches.FilteredRecord.Won, matches.FilteredRecord.Drawn, matches.FilteredRecord.Lost));
        Assert.Equal(2, matches.Upcoming.Count);
    }

    [Fact]
    public async Task Last_picks_by_date_when_the_game_lists_the_matches_out_of_order()
    {
        Fixtures(
            Match("2026-05-01", home: true, 1, 0),
            Match("2026-01-10", home: true, 0, 1),
            Match("2026-03-05", home: true, 2, 2),
            Match("2026-02-01", home: true, 1, 0));

        var matches = (await _service.GetMatchesAsync(last: 2)).Value;

        // The two latest by date, in the order the game gave them.
        Assert.Equal(["2026-05-01", "2026-03-05"], matches.Played.Select(m => m.Date.ToString("yyyy-MM-dd")));
    }

    [Fact]
    public async Task A_friendly_competition_with_friendlies_left_out_lists_nothing_and_the_record_is_empty()
    {
        Fixtures(In("Amistosos", Match("2026-07-20", home: true, 5, 0, friendly: true)), In("Série B", Match("2026-08-01", home: true, 1, 0)));

        var matches = (await _service.GetMatchesAsync(competition: "Amistosos")).Value;

        Assert.Empty(matches.Played);
        Assert.Equal(0, matches.FilteredRecord!.Played);
        Assert.Equal(1, matches.Overall.Played);
    }

    [Fact]
    public async Task A_last_larger_than_the_season_lists_every_match()
    {
        Season();

        Assert.Equal(5, (await _service.GetMatchesAsync(last: 50)).Value.Played.Count);
    }

    [Fact]
    public async Task A_competition_narrows_played_and_upcoming_ignoring_case_and_accents()
    {
        Season();

        var matches = (await _service.GetMatchesAsync(competition: "serie b")).Value;

        Assert.All(matches.Played, m => Assert.Equal("Série B", m.Competition));
        Assert.Equal(2, matches.Played.Count);
        Assert.Equal("Série B", Assert.Single(matches.Upcoming).Competition);
        Assert.Equal(5, matches.Overall.Played);
        Assert.Equal((2, 0, 1, 1), (matches.FilteredRecord!.Played, matches.FilteredRecord.Won, matches.FilteredRecord.Drawn, matches.FilteredRecord.Lost));
    }

    [Fact]
    public async Task A_unique_part_of_a_competition_name_will_do()
    {
        Season();

        var matches = (await _service.GetMatchesAsync(competition: "copa")).Value;

        Assert.Equal("Copa do Brasil", Assert.Single(matches.Played).Competition);
        Assert.Equal("Copa do Brasil", Assert.Single(matches.Upcoming).Competition);
    }

    [Fact]
    public async Task An_unknown_competition_is_refused_with_the_ones_that_have_matches()
    {
        Season();

        var error = Assert.IsType<ValidationError>((await _service.GetMatchesAsync(competition: "Libertadores")).Errors.Single());

        Assert.Equal("competition", error.PropertyName);
        Assert.Contains("Paulistão, Série B, Copa do Brasil", error.ErrorMessages.Single());
    }

    [Fact]
    public async Task An_ambiguous_part_of_a_name_is_refused()
    {
        Fixtures(In("Série A", Match("2026-01-10", true, 1, 0)), In("Série B", Match("2026-01-17", true, 1, 0)));

        var error = Assert.IsType<ValidationError>((await _service.GetMatchesAsync(competition: "serie")).Errors.Single());

        Assert.Contains("several", error.ErrorMessages.Single());
    }

    [Fact]
    public async Task From_and_to_bound_the_dates_inclusively_and_combine_with_last()
    {
        Season();

        var window = (await _service.GetMatchesAsync(from: "2026-01-17", to: "2026-04-20")).Value;
        Assert.Equal(["2026-01-17", "2026-04-10", "2026-04-20"], window.Played.Select(m => m.Date.ToString("yyyy-MM-dd")));
        Assert.Empty(window.Upcoming);

        var lastOfWindow = (await _service.GetMatchesAsync(from: "2026-01-17", to: "2026-04-20", last: 1)).Value;
        Assert.Equal("2026-04-20", Assert.Single(lastOfWindow.Played).Date.ToString("yyyy-MM-dd"));
    }

    [Fact]
    public async Task Without_upcoming_the_next_fixtures_are_left_out()
    {
        Season();

        var matches = (await _service.GetMatchesAsync(includeUpcoming: false)).Value;

        Assert.Empty(matches.Upcoming);
        Assert.Equal(5, matches.Played.Count);
        Assert.Null(matches.FilteredRecord);
    }

    [Fact]
    public async Task The_filtered_record_leaves_friendlies_out_even_when_they_are_listed()
    {
        Fixtures(Match("2026-07-20", home: true, 5, 0, friendly: true), Match("2026-08-01", home: true, 1, 0));

        var matches = (await _service.GetMatchesAsync(includeFriendlies: true, last: 2)).Value;

        Assert.Equal(2, matches.Played.Count);
        Assert.Equal(1, matches.FilteredRecord!.Played);
    }

    [Theory]
    [InlineData(0, null, null, "last")]
    [InlineData(null, "10/01/2026", null, "from")]
    [InlineData(null, null, "2026-13-01", "to")]
    [InlineData(null, "2026-05-01", "2026-04-01", "from")]
    public async Task Bad_filters_are_refused_without_reading_the_game(int? last, string? from, string? to, string property)
    {
        var result = await _service.GetMatchesAsync(last: last, from: from, to: to);

        Assert.Contains(result.Errors.OfType<ValidationError>(), e => e.PropertyName == property);
        await _game.DidNotReceiveWithAnyArgs().GetFixturesAsync(default);
    }
}
