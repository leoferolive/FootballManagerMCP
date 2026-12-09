using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Application.Services;
using FootballManager.Domain.Matches;
using FootballManager.Domain.Players;
using FootballManager.Domain.Tactics;
using FootballManager.Domain.Teams;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace FootballManager.Tests;

public class TeamsServiceTests
{
    private const int Barca = 100;
    private const int Rival = 200;

    private readonly ITeamsGameClient _game = Substitute.For<ITeamsGameClient>();
    private readonly TeamsService _service;

    public TeamsServiceTests()
    {
        _service = new TeamsService(_game);
        _game.GetTeamsAsync(Arg.Any<CancellationToken>()).Returns(
        [
            new KnownTeam(Barca, "Barcelone", "Liga"),
            new KnownTeam(Rival, "Atlético de Madrid", "Liga"),
            new KnownTeam(300, "Real Madrid", "Liga")
        ]);
        _game.GetSeasonAsync(default, default!, default).ReturnsForAnyArgs(new TeamSeason { TeamId = Barca, TeamName = "Barcelone" });
    }

    private static TeamMatch Played(
        string date, bool home, int ours, int theirs, bool friendly = false, TeamMatchStats? stats = null, TeamMatchStats? against = null,
        string? shape = null, string? outShape = null, params TeamLineupEntry[] lineup)
    {
        var us = new MatchSide { TeamId = Barca, TeamName = "Barcelone", Goals = ours, ExpectedGoals = ours };
        var them = new MatchSide { TeamId = Rival, TeamName = "Atlético", Goals = theirs, ExpectedGoals = theirs };

        return new TeamMatch
        {
            Summary = new MatchSummary
            {
                Date = DateOnly.Parse(date),
                IsPlayed = true,
                IsFriendly = friendly,
                TeamId = Barca,
                Home = home ? us : them,
                Away = home ? them : us,
                Formation = shape,
                OutOfPossessionFormation = outShape
            },
            Stats = stats,
            OpponentStats = against,
            Lineup = [.. lineup]
        };
    }

    private static TeamLineupEntry Starter(int? id, string? name, string position, string role, bool starter = true)
    {
        TacticalPosition.TryParse(position, out var parsed);
        return new TeamLineupEntry { PlayerId = id, Name = name, IsStarter = starter, InPossessionPosition = parsed, InPossessionRole = role };
    }

    private void Season(params TeamMatch[] matches)
    {
        _game.GetSeasonAsync(Barca, Arg.Any<IReadOnlyCollection<PlayerStatGroup>>(), Arg.Any<CancellationToken>()).Returns(new TeamSeason
        {
            TeamId = Barca,
            TeamName = "Barcelone",
            Matches = [.. matches],
            Squad =
            [
                new Player { Id = 1, Name = "Bench", SeasonStats = new PlayerSeasonStats { Appearances = 2 } },
                new Player { Id = 2, Name = "Regular", SeasonStats = new PlayerSeasonStats { Appearances = 30 } },
                new Player { Id = 3, Name = "Unplayed" }
            ]
        });
    }

    [Fact]
    public async Task A_team_is_reported_by_its_name_in_the_games_language_ignoring_accents()
    {
        var result = await _service.GetTeamAsync("atletico de madrid");

        Assert.True(result.IsSuccess);
        await _game.Received(1).GetSeasonAsync(Rival, Arg.Any<IReadOnlyCollection<PlayerStatGroup>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_club_the_search_found_is_reported_when_the_leagues_do_not_have_it()
    {
        _game.GetSearchedTeamAsync(777, Arg.Any<CancellationToken>()).Returns(new KnownTeam(777, "Real Vilanova", "Paulista"));

        var result = await _service.GetTeamAsync("777");

        Assert.True(result.IsSuccess);
        await _game.Received(1).GetSeasonAsync(777, Arg.Any<IReadOnlyCollection<PlayerStatGroup>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task An_id_nobody_has_listed_fails_with_a_hint_to_search_first()
    {
        _game.GetSearchedTeamAsync(777, Arg.Any<CancellationToken>()).Returns((KnownTeam?)null);

        var result = await _service.GetTeamAsync("777");

        Assert.Contains("search for it first", Assert.IsType<ValidationError>(result.Errors.Single()).ErrorMessages.Single());
        await _game.DidNotReceiveWithAnyArgs().GetSeasonAsync(default, default!, default);
    }

    [Fact]
    public async Task A_name_that_is_close_to_none_lists_the_leagues_teams()
    {
        var result = await _service.GetTeamAsync("Zzzz");

        var message = Assert.IsType<ValidationError>(result.Errors.Single()).ErrorMessages.Single();
        Assert.Contains("No team called 'Zzzz'", message);
        Assert.Contains("Barcelone (Liga, id 100)", message);
    }

    [Fact]
    public async Task A_name_sharing_a_word_with_a_team_suggests_it()
    {
        var result = await _service.GetTeamAsync("Madri");

        // "Madri" is contained in two names: the report asks for the full name.
        Assert.Contains("matches several teams", Assert.IsType<ValidationError>(result.Errors.Single()).ErrorMessages.Single());
    }

    [Fact]
    public async Task A_misspelled_name_suggests_the_teams_with_a_shared_prefix()
    {
        var result = await _service.GetTeamAsync("Barcelona");

        var message = Assert.IsType<ValidationError>(result.Errors.Single()).ErrorMessages.Single();
        Assert.Contains("Close ones: Barcelone (Liga, id 100)", message);
        Assert.DoesNotContain("Real Madrid", message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_blank_team_is_refused(string team)
    {
        var result = await _service.GetTeamAsync(team);

        Assert.Contains("Name the team", Assert.IsType<ValidationError>(result.Errors.Single()).ErrorMessages.Single());
    }

    [Fact]
    public async Task A_game_that_is_down_is_reported_as_unavailable()
    {
        _game.GetTeamsAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new GameUnavailableException("down"));

        Assert.IsType<GameUnavailableError>((await _service.GetTeamAsync("Barcelone")).Errors.Single());
    }

    [Fact]
    public async Task The_record_leaves_out_friendlies_and_matches_not_played_and_splits_by_venue()
    {
        var upcoming = Played("2026-09-01", home: true, 0, 0);
        upcoming.Summary.IsPlayed = false;
        Season(
            Played("2026-08-01", home: true, 2, 0),
            Played("2026-08-08", home: false, 1, 1),
            Played("2026-07-20", home: true, 9, 0, friendly: true),
            upcoming);

        var report = (await _service.GetTeamAsync("Barcelone")).Value;

        Assert.Equal((2, 1, 1, 0, 3, 1), (report.Overall.Played, report.Overall.Won, report.Overall.Drawn, report.Overall.Lost, report.Overall.GoalsFor, report.Overall.GoalsAgainst));
        Assert.Equal(1, report.Home.Played);
        Assert.Equal(1, report.Away.Played);
        Assert.Equal(2, report.Played.Count);
        Assert.Single(report.Upcoming);
    }

    [Fact]
    public async Task The_style_averages_only_the_matches_the_game_kept_numbers_for()
    {
        Season(
            Played("2026-08-01", home: true, 1, 0,
                stats: new TeamMatchStats { Possession = 60, Shots = 10 }, against: new TeamMatchStats { Possession = 40, Shots = 4 }),
            Played("2026-08-08", home: false, 1, 0,
                stats: new TeamMatchStats { Possession = 50 }, against: new TeamMatchStats { Possession = 50, Shots = 8 }),
            Played("2026-08-15", home: true, 3, 0));

        var report = (await _service.GetTeamAsync("Barcelone")).Value;

        Assert.Equal(2, report.Style.Matches);
        Assert.Equal(55, report.Style.For.Possession);
        Assert.Equal(10, report.Style.For.Shots);
        Assert.Null(report.Style.For.Tackles);
        Assert.Equal(6, report.Style.Against.Shots);
        Assert.Equal(1, report.HomeStyle.Matches);
        Assert.Equal(60, report.HomeStyle.For.Possession);
        Assert.Equal(1, report.AwayStyle.Matches);
    }

    [Fact]
    public async Task A_style_with_no_numbers_has_no_averages()
    {
        Season(Played("2026-08-01", home: true, 1, 0));

        var report = (await _service.GetTeamAsync("Barcelone")).Value;

        Assert.Equal(0, report.Style.Matches);
        Assert.Null(report.Style.For.Possession);
    }

    [Fact]
    public async Task The_usual_lineup_counts_shapes_and_starts_and_ignores_the_bench()
    {
        Season(
            Played("2026-08-01", true, 1, 0, shape: "4-3-3", outShape: "4-5-1", lineup: [Starter(1, "Ana", "DC", "Stopper"), Starter(2, "Bia", "STL", "Poacher"), Starter(9, "Sub", "ST", "Poacher", starter: false)]),
            Played("2026-08-08", false, 1, 0, shape: "4-3-3", lineup: [Starter(1, "Ana", "DC", "Stopper"), Starter(2, "Bia", "ST", "Poacher")]),
            Played("2026-08-15", true, 1, 0, shape: "3-5-2", lineup: [Starter(1, "Ana", "DC", "Ball-Playing Defender")]),
            Played("2026-08-22", true, 1, 0, lineup: [Starter(null, "Guest", "GK", "Keeper")]));

        var usual = (await _service.GetTeamAsync("Barcelone")).Value.Lineup;

        Assert.Equal(2, usual.InPossessionShapes["4-3-3"]);
        Assert.Equal(1, usual.InPossessionShapes["3-5-2"]);
        Assert.Equal("4-3-3", usual.InPossessionShapes.Keys.First());
        Assert.Equal(1, usual.OutOfPossessionShapes["4-5-1"]);
        Assert.DoesNotContain(usual.Players, p => p.Name == "Sub");
        var ana = usual.Players.First();
        Assert.Equal((1, "Ana", 3, "DC", "Stopper"), (ana.PlayerId, ana.Name, ana.Starts, ana.Position, ana.Role));
        Assert.Equal("Bia", usual.Players[1].Name);
        Assert.Equal("Guest", usual.Players.Single(p => p.PlayerId is null).Name);
    }

    [Fact]
    public async Task Only_the_most_regular_starters_are_listed()
    {
        var lineup = Enumerable.Range(1, TeamsService.RegularPlayersShown + 4).Select(id => Starter(id, $"P{id}", "DC", "Stopper")).ToArray();
        Season(Played("2026-08-01", true, 1, 0, lineup: lineup));

        Assert.Equal(TeamsService.RegularPlayersShown, (await _service.GetTeamAsync("Barcelone")).Value.Lineup.Players.Count);
    }

    [Fact]
    public async Task The_squad_is_ordered_by_appearances_with_the_unplayed_last()
    {
        Season();

        var squad = (await _service.GetTeamAsync("Barcelone")).Value.Squad;

        Assert.Equal(["Regular", "Bench", "Unplayed"], squad.Select(p => p.Name));
    }
}

public class TeamLookupEdgeCaseTests
{
    private static readonly List<KnownTeam> Teams =
    [
        new(1, "Flamengo", "Serie A"),
        new(2, "Fluminense", "Serie A"),
        new(3, "Flamengo", "Copa"),
        new(555, "1860", "Cup")
    ];

    private static string Text(FluentResults.Result<KnownTeam> result)
    {
        return string.Concat(result.Errors.OfType<ValidationError>().SelectMany(e => e.ErrorMessages));
    }

    [Fact]
    public void The_same_team_listed_twice_is_one_team()
    {
        var teams = new List<KnownTeam> { new(1, "Flamengo", "Serie A"), new(1, "Flamengo", "Copa") };

        Assert.Equal(1, TeamsService.Find("Flamengo", teams).Value.Id);
    }

    [Fact]
    public void Two_teams_with_the_same_name_are_ambiguous_but_either_id_picks_one()
    {
        Assert.Contains("matches several", Text(TeamsService.Find("Flamengo", Teams)));
        Assert.Equal(3, TeamsService.Find("3", Teams).Value.Id);
    }

    [Fact]
    public void A_name_that_contains_the_one_given_is_found_when_it_is_the_only_one()
    {
        Assert.Equal(2, TeamsService.Find("Fluminense FC", Teams).Value.Id);
    }

    [Fact]
    public void An_id_that_is_also_part_of_a_name_but_unknown_falls_back_to_the_name_match()
    {
        // "186" is no id here, but it is part of the name "1860": a partial match, not "no team with id".
        Assert.Equal(555, TeamsService.Find("186", Teams).Value.Id);
    }

    [Fact]
    public void No_teams_at_all_gives_no_suggestions()
    {
        var found = TeamsService.Find("Flamengo", []);

        Assert.True(found.IsFailed);
        Assert.Contains("Close ones: .", Text(found));
    }
}
