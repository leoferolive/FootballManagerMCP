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

public class DatabaseSearchServiceTests
{
    private readonly IDatabaseSearchGameClient _game = Substitute.For<IDatabaseSearchGameClient>();
    private readonly DatabaseSearchService _service;

    public DatabaseSearchServiceTests()
    {
        _service = new DatabaseSearchService(_game);
        _game.SearchAsync(default!, default!, default, default).ReturnsForAnyArgs(new DatabaseSearch { Query = "x", Total = 1 });
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_blank_text_is_refused_without_asking_the_game(string? query)
    {
        var result = await _service.SearchAsync(query);

        var error = Assert.IsType<ValidationError>(result.Errors.Single());
        Assert.Equal("query", error.PropertyName);
        await _game.DidNotReceiveWithAnyArgs().SearchAsync(default!, default!, default, default);
    }

    [Fact]
    public async Task A_text_over_the_limit_is_refused_but_one_at_the_limit_is_not()
    {
        Assert.True((await _service.SearchAsync(new string('a', DatabaseSearchService.MaxQueryLength + 1))).IsFailed);
        Assert.True((await _service.SearchAsync(new string('a', DatabaseSearchService.MaxQueryLength))).IsSuccess);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(DatabaseSearchService.MaxLimit + 1)]
    public async Task A_limit_out_of_range_is_refused(int limit)
    {
        var result = await _service.SearchAsync("Ituano", limit: limit);

        Assert.Equal("limit", Assert.IsType<ValidationError>(result.Errors.Single()).PropertyName);
    }

    [Fact]
    public async Task The_text_is_trimmed_and_the_defaults_are_filled_in()
    {
        await _service.SearchAsync("  Ituano  ");

        await _game.Received(1).SearchAsync("Ituano", Arg.Is<IReadOnlyCollection<DatabaseRecordKind>>(k => k.Count == 0), DatabaseSearchService.DefaultLimit, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task The_kinds_and_limit_asked_for_reach_the_game()
    {
        DatabaseRecordKind[] kinds = [DatabaseRecordKind.Club, DatabaseRecordKind.Staff];

        await _service.SearchAsync("Ituano", kinds, DatabaseSearchService.MaxLimit);

        await _game.Received(1).SearchAsync("Ituano", kinds, DatabaseSearchService.MaxLimit, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_game_that_is_down_is_reported_as_unavailable()
    {
        _game.SearchAsync(default!, default!, default, default).ReturnsForAnyArgs<Task<DatabaseSearch>>(_ => throw new GameUnavailableException("down"));

        var result = await _service.SearchAsync("Ituano");

        Assert.IsType<GameUnavailableError>(result.Errors.Single());
    }

    [Fact]
    public async Task A_game_that_rejects_the_search_is_reported_as_a_validation_error()
    {
        _game.SearchAsync(default!, default!, default, default).ReturnsForAnyArgs<Task<DatabaseSearch>>(_ => throw new GameRejectedException("no screen"));

        var result = await _service.SearchAsync("Ituano");

        var error = Assert.IsType<ValidationError>(result.Errors.Single());
        Assert.Equal("game", error.PropertyName);
        Assert.Contains("no screen", error.ErrorMessages);
    }
}

public class InboxServiceTests
{
    private readonly IInboxGameClient _game = Substitute.For<IInboxGameClient>();
    private readonly InboxService _service;

    public InboxServiceTests()
    {
        _service = new InboxService(_game);
        _game.GetInboxAsync(default, default, default, default, default).ReturnsForAnyArgs(new Inbox { Total = 3 });
    }

    [Theory]
    [InlineData(0)]
    [InlineData(InboxService.MaxLimit + 1)]
    public async Task A_limit_out_of_range_is_refused(int limit)
    {
        var result = await _service.GetInboxAsync(limit: limit);

        Assert.Equal("limit", Assert.IsType<ValidationError>(result.Errors.Single()).PropertyName);
        await _game.DidNotReceiveWithAnyArgs().GetInboxAsync(default, default, default, default, default);
    }

    [Fact]
    public async Task A_negative_skip_is_refused()
    {
        var result = await _service.GetInboxAsync(skip: -1);

        Assert.Equal("skip", Assert.IsType<ValidationError>(result.Errors.Single()).PropertyName);
    }

    [Fact]
    public async Task The_defaults_ask_for_a_page_of_the_default_size()
    {
        var result = await _service.GetInboxAsync();

        Assert.Equal(3, result.Value.Total);
        await _game.Received(1).GetInboxAsync(false, 0, InboxService.DefaultLimit, false, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task What_was_asked_for_reaches_the_game_in_its_own_order()
    {
        await _service.GetInboxAsync(unreadOnly: true, limit: InboxService.MaxLimit, skip: 20, includeArticles: true);

        await _game.Received(1).GetInboxAsync(true, 20, InboxService.MaxLimit, true, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_game_that_is_down_is_reported_as_unavailable()
    {
        _game.GetInboxAsync(default, default, default, default, default).ReturnsForAnyArgs<Task<Inbox>>(_ => throw new GameUnavailableException("down"));

        Assert.IsType<GameUnavailableError>((await _service.GetInboxAsync()).Errors.Single());
    }
}

public class SquadServiceTests
{
    private readonly ISquadGameClient _game = Substitute.For<ISquadGameClient>();
    private readonly SquadService _service;

    public SquadServiceTests()
    {
        _service = new SquadService(_game);
    }

    private void Returns(params Player[] players)
    {
        _game.GetSquadAsync(default!, default, default, default)
            .ReturnsForAnyArgs(_ => new Squad { TeamName = "Ituano", Players = [.. players] });
    }

    private static Player Plain() => new() { Id = 1, Name = "A" };

    private static Player WithAbility() => new() { Id = 2, Name = "B", CurrentAbility = 120 };

    [Fact]
    public async Task Without_attributes_none_are_asked_for()
    {
        Returns(Plain());

        await _service.GetSquadAsync();

        await _game.Received(1).GetSquadAsync(
            Arg.Is<IReadOnlyCollection<AttributeDefinition>>(a => a.Count == 0), false, false, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Visible_attributes_never_include_the_hidden_ones()
    {
        Returns(Plain());

        await _service.GetSquadAsync(includeAttributes: true, includeStats: true);

        await _game.Received(1).GetSquadAsync(
            Arg.Is<IReadOnlyCollection<AttributeDefinition>>(a => a.Count == PlayerAttributes.Visible.Count && a.All(d => !d.IsHidden)),
            false, true, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Hidden_values_are_asked_for_only_when_requested()
    {
        Returns(WithAbility());

        await _service.GetSquadAsync(includeHidden: true);

        await _game.Received(1).GetSquadAsync(
            Arg.Is<IReadOnlyCollection<AttributeDefinition>>(a => a.Count == PlayerAttributes.Hidden.Count && a.All(d => d.IsHidden)),
            true, false, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Hidden_values_the_game_masked_are_flagged()
    {
        Returns(Plain());

        Assert.True((await _service.GetSquadAsync(includeHidden: true)).Value.HiddenDataMasked);
    }

    [Fact]
    public async Task Hidden_values_the_game_showed_are_not_flagged()
    {
        Returns(Plain(), WithAbility());

        Assert.False((await _service.GetSquadAsync(includeHidden: true)).Value.HiddenDataMasked);
    }

    [Fact]
    public async Task The_mask_flag_stays_off_when_hidden_values_were_not_asked_for()
    {
        Returns(Plain());

        Assert.False((await _service.GetSquadAsync()).Value.HiddenDataMasked);
    }

    [Fact]
    public async Task A_game_that_is_down_is_reported_as_unavailable()
    {
        _game.GetSquadAsync(default!, default, default, default).ThrowsAsyncForAnyArgs(new GameUnavailableException("down"));

        Assert.IsType<GameUnavailableError>((await _service.GetSquadAsync()).Errors.Single());
    }
}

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
        var us = new MatchSide { TeamId = Us, TeamName = "Ituano", Goals = ours, ExpectedGoals = ours };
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
        _game.GetFixturesAsync(default).ReturnsForAnyArgs(new TeamFixtures { TeamName = "Ituano", Fixtures = [.. matches] });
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
        Assert.Equal("Ituano", matches.TeamName);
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
}

public class TacticsServiceTests
{
    private readonly ITacticsGameClient _game = Substitute.For<ITacticsGameClient>();
    private readonly TacticsService _service;

    public TacticsServiceTests()
    {
        _service = new TacticsService(_game);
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
            TeamName = "Ituano",
            Active = new ActiveTactic { Lineup = [position] }
        });

        var tactics = (await _service.GetTacticsAsync()).Value;

        Assert.Equal(["High", "WiderHigh", "Low", "Unrated"], tactics.Active.Lineup[0].InPossession.RoleOptions.Select(r => r.Role));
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
}
