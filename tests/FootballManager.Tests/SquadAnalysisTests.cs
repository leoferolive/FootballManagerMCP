using FluentResults;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Application.Services;
using FootballManager.Domain.Common;
using FootballManager.Domain.Percentiles;
using FootballManager.Domain.Players;
using FootballManager.Domain.Replacements;
using FootballManager.Domain.Tactics;
using FootballManager.Domain.Teams;
using NSubstitute;

namespace FootballManager.Tests;

// The analysis tools on another squad of the user's club (#234): the squad parameter is the one get_squad has; by default nothing
// changes (the first team, no extra reads). A youth squad's players belong to no league's clubs, so they are ranked against the
// user's league with a warning, never as zeros, and what the game didn't answer stays a warning.
public class SquadAnalysisTests
{
    private const string Tackles = "tacklesCompletedPer90";
    private const string Lost = "possessionLostPer90";

    // squad is the 11th parameter of ISquadService.GetSquadAsync.
    private static string? SquadArg(NSubstitute.Core.ICall call) => call.GetArguments()[10] as string;

    private static string? SquadArg(NSubstitute.Core.CallInfo call) => call.Args()[10] as string;

    private static Player WithStats(int id, int minutes, double tackles, double lost, decimal? wage = null, PitchPosition position = PitchPosition.DC)
    {
        var detail = new PlayerSeasonDetail { Usage = new PlayerUsage { Minutes = minutes, Detailed = true } };

        foreach (var (stat, value) in new[] { ("TacklesCompletedPer90", tackles), ("PossessionLostPer90", lost) })
        {
            var group = PlayerStatKeys.Resolve(stat)!.Group!.Value;

            if (!detail.Groups.TryGetValue(group, out var values))
            {
                detail.Groups[group] = values = [];
            }

            values[PlayerStatKeys.Names[group].First(n => n.Equals(stat, StringComparison.OrdinalIgnoreCase))] = value;
        }

        return new Player
        {
            Id = id,
            Name = $"Player {id}",
            Age = 18,
            PositionCodes = [position],
            StatGroups = detail,
            Contract = wage is null ? null : new PlayerContract { Wage = new MoneyValue { Amount = wage, Display = $"{wage}" }, EndDate = "2028-06-30" }
        };
    }

    private static Squad Youth(params Player[] players) => new() { TeamName = "Ituano Sub-20", TeamId = 77, SquadKey = "youth1", Players = [.. players], Warnings = ["season numbers may count the whole club"] };

    // ---- get_player_percentiles

    private sealed class Percentiles
    {
        public readonly ITeamsGameClient Game = Substitute.For<ITeamsGameClient>();
        public readonly IPlayerLeagueGameClient Leagues = Substitute.For<IPlayerLeagueGameClient>();
        public readonly ISquadService Squads = Substitute.For<ISquadService>();
        public readonly PercentilesService Service;

        public Percentiles()
        {
            Service = new PercentilesService(Game, Leagues, new PeerPoolCache(), Squads);
            Game.GetCompetitionTeamsAsync(Arg.Any<CancellationToken>()).Returns(
            [
                new CompetitionTeams("Liga", [new KnownTeam(1, "Alfa", "Liga"), new KnownTeam(2, "Beta", "Liga")])
            ]);
            Game.GetGameDateAsync(Arg.Any<CancellationToken>()).Returns(new DateOnly(2026, 10, 1));
            Game.GetSquadAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(call =>
                Enumerable.Range(1, 12).Where(i => (i <= 6 ? 1 : 2) == call.Arg<int>())
                    .Select(i => WithStats(i, 1500, i, 13 - i)).ToList());
        }
    }

    [Fact]
    public async Task A_youth_player_is_ranked_against_the_users_league_with_a_warning_and_is_never_looked_up_as_a_foreign_player()
    {
        var fakes = new Percentiles();
        fakes.Squads.GetSquadAsync(default, default, default, default, default, default, default, default).ReturnsForAnyArgs(Result.Ok(Youth(WithStats(100, 1500, 6.5, 6.5))));

        var result = await fakes.Service.GetPercentilesAsync(new PercentilesQuery([100], Metrics: [Tackles], Squad: "youth1"));

        Assert.True(result.IsSuccess, string.Join("; ", result.Errors.Select(e => e.Message)));
        var player = Assert.Single(result.Value.Players);
        Assert.Equal("Liga", player.Competition);
        Assert.Equal(6.5, player.Metrics.Single().Value);
        Assert.Empty(result.Value.NotFound);
        Assert.Contains(result.Value.Warnings, w => w.Contains("1 player(s) read from another squad of the club"));
        Assert.Contains("season numbers may count the whole club", result.Value.Warnings);
        await fakes.Leagues.DidNotReceiveWithAnyArgs().GetLeagueOfPlayerAsync(default, default);
    }

    [Fact]
    public async Task A_squad_player_also_in_the_first_team_is_ranked_with_the_numbers_read_with_the_squad_not_the_leagues_pool()
    {
        var fakes = new Percentiles();
        // Player 3 is also in Alfa's first team (3 tackles there); read with the youth squad he has 6.5.
        fakes.Squads.GetSquadAsync(default, default, default, default, default, default, default, default).ReturnsForAnyArgs(Result.Ok(Youth(WithStats(3, 1500, 6.5, 6.5))));

        var result = await fakes.Service.GetPercentilesAsync(new PercentilesQuery([3], Metrics: [Tackles], Squad: "youth1"));

        Assert.True(result.IsSuccess, string.Join("; ", result.Errors.Select(e => e.Message)));
        var player = Assert.Single(result.Value.Players);
        Assert.Equal("Liga", player.Competition);
        Assert.Equal(6.5, player.Metrics.Single().Value);
        Assert.Contains(result.Value.Warnings, w => w.Contains("1 player(s) read from another squad of the club"));
    }

    [Fact]
    public async Task A_youth_player_with_too_few_minutes_is_excluded_not_ranked_as_zero()
    {
        var fakes = new Percentiles();
        fakes.Squads.GetSquadAsync(default, default, default, default, default, default, default, default).ReturnsForAnyArgs(Result.Ok(Youth(WithStats(100, 300, 6.5, 6.5))));

        var result = await fakes.Service.GetPercentilesAsync(new PercentilesQuery([100], Metrics: [Tackles], Squad: "youth1"));

        var player = Assert.Single(result.Value.Players);
        Assert.Contains("300 minutes", player.Excluded);
        Assert.Empty(player.Metrics);
    }

    [Fact]
    public async Task A_player_not_in_the_squad_asked_for_is_not_ranked_and_a_warning_names_him()
    {
        var fakes = new Percentiles();
        fakes.Squads.GetSquadAsync(default, default, default, default, default, default, default, default).ReturnsForAnyArgs(Result.Ok(Youth(WithStats(100, 1500, 6.5, 6.5))));

        var result = await fakes.Service.GetPercentilesAsync(new PercentilesQuery([100, 101], Metrics: [Tackles], Squad: "youth1"));

        Assert.Equal(100, Assert.Single(result.Value.Players).PlayerId);
        Assert.Contains(101, result.Value.NotFound);
        Assert.Contains(result.Value.Warnings, w => w.Contains("101") && w.Contains("youth1"));
    }

    [Fact]
    public async Task A_player_missing_from_the_squad_is_never_searched_in_the_game_even_when_none_is_in_it()
    {
        var fakes = new Percentiles();
        fakes.Leagues.GetLeagueOfPlayerAsync(101, Arg.Any<CancellationToken>()).Returns(new CompetitionTeams("Liga", [new KnownTeam(1, "Alfa", "Liga")]));
        fakes.Squads.GetSquadAsync(default, default, default, default, default, default, default, default).ReturnsForAnyArgs(Result.Ok(Youth(WithStats(100, 1500, 6.5, 6.5))));

        var some = await fakes.Service.GetPercentilesAsync(new PercentilesQuery([100, 101], Metrics: [Tackles], Squad: "youth1"));
        var none = await fakes.Service.GetPercentilesAsync(new PercentilesQuery([101], Metrics: [Tackles], Squad: "youth1"));

        Assert.Equal([101], some.Value.NotFound);
        Assert.Equal([101], none.Value.NotFound);
        Assert.Empty(none.Value.Players);
        Assert.Contains(none.Value.Warnings, w => w.Contains("101") && w.Contains("youth1"));
        await fakes.Leagues.DidNotReceiveWithAnyArgs().GetLeagueOfPlayerAsync(default, default);
    }

    [Fact]
    public async Task A_youth_player_whose_season_numbers_were_not_answered_is_unknown_not_zero_minutes()
    {
        var fakes = new Percentiles();
        var unread = new Player { Id = 100, Name = "Player 100", PositionCodes = [PitchPosition.DC] };
        fakes.Squads.GetSquadAsync(default, default, default, default, default, default, default, default).ReturnsForAnyArgs(Result.Ok(Youth(unread)));

        var result = await fakes.Service.GetPercentilesAsync(new PercentilesQuery([100], Metrics: [Tackles], Squad: "youth1"));

        var player = Assert.Single(result.Value.Players);
        Assert.Contains("unknown, not 0 minutes", player.Excluded);
        Assert.DoesNotContain("0 minutes this season", player.Excluded);
        Assert.Empty(player.Metrics);
    }

    [Fact]
    public async Task A_squad_the_game_cant_name_is_the_squads_error_and_without_squad_nothing_else_is_read()
    {
        var fakes = new Percentiles();
        fakes.Squads.GetSquadAsync(default, default, default, default, default, default, default, default)
            .ReturnsForAnyArgs(Result.Fail<Squad>(new ValidationError("squad", ["The club has no squad 'x'."])));

        var failed = await fakes.Service.GetPercentilesAsync(new PercentilesQuery([100], Squad: "x"));
        Assert.True(failed.HasError<ValidationError>());

        fakes.Squads.ClearReceivedCalls();
        var plain = await fakes.Service.GetPercentilesAsync(new PercentilesQuery([1], Metrics: [Tackles]));
        Assert.True(plain.IsSuccess);
        await fakes.Squads.DidNotReceiveWithAnyArgs().GetSquadAsync(default, default, default, default, default, default, default, default);
    }

    [Fact]
    public async Task The_first_team_chosen_as_squad_is_ranked_the_usual_way()
    {
        var fakes = new Percentiles();
        fakes.Squads.GetSquadAsync(default, default, default, default, default, default, default, default)
            .ReturnsForAnyArgs(Result.Ok(new Squad { TeamName = "Ituano", Players = [WithStats(1, 1500, 1, 12)] }));
        fakes.Leagues.GetLeagueOfPlayerAsync(1, Arg.Any<CancellationToken>()).Returns((CompetitionTeams?)null);

        var result = await fakes.Service.GetPercentilesAsync(new PercentilesQuery([1], Metrics: [Tackles], Squad: "first"));

        Assert.True(result.IsSuccess);
        Assert.Equal(1, Assert.Single(result.Value.Players).PlayerId);
        Assert.DoesNotContain(result.Value.Warnings, w => w.Contains("another squad"));
    }

    // ---- get_squad_cost_benefit

    private static (CostBenefitService Service, ISquadService Squads, IPercentilesService Percentiles) CostBenefit(Squad squad)
    {
        var squads = Substitute.For<ISquadService>();
        squads.GetSquadAsync(default, default, default, default, default, default, default, default).ReturnsForAnyArgs(Result.Ok(squad));
        var percentiles = Substitute.For<IPercentilesService>();
        percentiles.GetPercentilesForManyAsync(default!, default).ReturnsForAnyArgs(Result.Ok(new PercentileReport { Competition = "Liga", Date = "2026-10-01", MinMinutes = 900 }));
        return (new CostBenefitService(squads, percentiles), squads, percentiles);
    }

    [Fact]
    public async Task Cost_benefit_by_default_reads_the_first_team_as_ever_and_ranks_nobody_from_outside()
    {
        var (service, squads, percentiles) = CostBenefit(new Squad { TeamName = "Ituano", Players = [WithStats(1, 1500, 3, 3, 100)] });

        var report = await service.GetSquadCostBenefitAsync(new CostBenefitQuery());

        Assert.True(report.IsSuccess);
        var call = squads.ReceivedCalls().Single(c => c.GetMethodInfo().Name == nameof(ISquadService.GetSquadAsync));
        Assert.Null(SquadArg(call));
        Assert.False((bool)call.GetArguments()[2]!);
        var query = (PercentilesQuery)percentiles.ReceivedCalls().Single().GetArguments()[0]!;
        Assert.Null(query.External);
        Assert.DoesNotContain(report.Value.Warnings, w => w.Contains("Squad youth1"));
    }

    [Fact]
    public async Task Cost_benefit_of_a_youth_squad_reads_it_with_its_season_numbers_and_ranks_its_players_against_the_peers_with_a_warning()
    {
        var youth = Youth(WithStats(100, 1500, 3, 3, 10), WithStats(101, 1200, 4, 4, 20));
        var (service, squads, percentiles) = CostBenefit(youth);

        var report = await service.GetSquadCostBenefitAsync(new CostBenefitQuery(Squad: "youth1"));

        Assert.True(report.IsSuccess);
        var call = squads.ReceivedCalls().Single(c => c.GetMethodInfo().Name == nameof(ISquadService.GetSquadAsync));
        Assert.Equal("youth1", SquadArg(call));
        Assert.True((bool)call.GetArguments()[2]!);
        var query = (PercentilesQuery)percentiles.ReceivedCalls().Single().GetArguments()[0]!;
        Assert.Equal([100, 101], query.External!.Select(p => p.Id));
        Assert.Contains(report.Value.Warnings, w => w.Contains("Squad youth1") && w.Contains("rough"));
        Assert.Contains("season numbers may count the whole club", report.Value.Warnings);
    }

    [Fact]
    public async Task Cost_benefit_of_a_loaned_in_youth_player_uses_the_full_contract_wage_and_says_so()
    {
        var loanedIn = WithStats(100, 1500, 3, 3, null);
        loanedIn.Contract = new PlayerContract { FullWage = new MoneyValue { Amount = 200, Display = "200" }, EndDate = "2028-06-30" };
        var (service, _, _) = CostBenefit(Youth(loanedIn, WithStats(101, 1500, 3, 3, 100)));

        var report = await service.GetSquadCostBenefitAsync(new CostBenefitQuery(Squad: "youth1"));

        var player = report.Value.Players.Single(p => p.PlayerId == 100);
        Assert.Equal("fullContract", player.WageBasis);
        Assert.Contains(report.Value.Warnings, w => w.Contains("fullContract") && w.Contains("Player 100"));
    }

    // ---- find_replacements

    private static (ReplacementsService Service, ISquadService Squads) Replacements(Player incumbent, Squad? other)
    {
        var squads = Substitute.For<ISquadService>();
        squads.GetSquadAsync(default, default, default, default, default, default, default, default).ReturnsForAnyArgs(call =>
            SquadArg(call) is null
                ? Result.Ok(new Squad { TeamName = "Ituano", Players = [incumbent] })
                : other is null ? Result.Fail<Squad>(new ValidationError("squad", ["The club has no squad."])) : Result.Ok(other));
        var percentiles = Substitute.For<IPercentilesService>();
        percentiles.GetPeerMetricsAsync(default!, default).ReturnsForAnyArgs(Result.Fail<PeerMetrics>(new ValidationError("competition", ["none"])));
        return (new ReplacementsService(squads, percentiles, Substitute.For<IScoutingService>()), squads);
    }

    [Fact]
    public async Task The_candidates_of_a_squad_are_its_players_who_can_play_the_group_with_the_minutes_and_the_rest_is_named()
    {
        var incumbent = WithStats(1, 2000, 4, 10, 1000);
        var good = WithStats(100, 1200, 4.4, 9, 100);
        var weak = WithStats(101, 1200, 1, 20, 50);
        var few = WithStats(102, 200, 5, 5, 50);
        var winger = WithStats(103, 1200, 5, 5, 50, PitchPosition.AML);
        var (service, squads) = Replacements(incumbent, Youth(good, weak, few, winger));

        var result = await service.FindReplacementsAsync(new ReplacementsQuery(1, Squad: "youth1", PositionGroup: "CB", Metrics: [Tackles, Lost]));

        Assert.True(result.IsSuccess, string.Join("; ", result.Errors.Select(e => e.Message)));
        var audit = result.Value;
        Assert.Equal(ReplacementSource.Squad, audit.Source);
        Assert.Equal([100], audit.Candidates.Select(c => c.PlayerId));
        Assert.Equal(ReplacementAudit.CostConfidenceKnown, audit.Candidates[0].CostConfidence);
        Assert.Equal(0.1, audit.Candidates[0].WageVsIncumbent);
        Assert.Contains(audit.Warnings, w => w.Contains("under 900 season minute(s)"));
        Assert.Contains(audit.Warnings, w => w.Contains("can't play CB"));
        Assert.Contains(audit.Warnings, w => w.Contains("the squad asked for") && w.Contains("rough"));
        Assert.Contains("season numbers may count the whole club", audit.Warnings);
        var other = squads.ReceivedCalls().Select(c => SquadArg(c)).ToList();
        Assert.Equal([null, "youth1"], other);
    }

    [Fact]
    public async Task A_squad_with_another_source_is_refused_and_without_squad_the_audit_reads_no_other_squad()
    {
        var (service, squads) = Replacements(WithStats(1, 2000, 4, 10, 1000), Youth());

        var both = await service.FindReplacementsAsync(new ReplacementsQuery(1, ReplacementSource.Shortlist, Squad: "youth1"));
        Assert.True(both.HasError<ValidationError>());

        var bare = await service.FindReplacementsAsync(new ReplacementsQuery(1, ReplacementSource.Squad));
        Assert.True(bare.HasError<ValidationError>());
        Assert.DoesNotContain(squads.ReceivedCalls(), c => c.GetMethodInfo().Name == nameof(ISquadService.GetSquadAsync));

        var plain = await service.FindReplacementsAsync(new ReplacementsQuery(1, ReplacementSource.League));
        Assert.DoesNotContain(squads.ReceivedCalls(), c => SquadArg(c) is not null);
        Assert.True(plain.IsFailed);
    }

    [Fact]
    public async Task A_candidate_without_tracked_numbers_is_counted_even_when_minMinutes_is_zero_and_a_loaned_in_wage_falls_back_to_the_full_contract()
    {
        var incumbent = WithStats(1, 2000, 4, 10, 1000);
        var loanedIn = WithStats(100, 1200, 4.4, 9, null);
        loanedIn.Contract = new PlayerContract { FullWage = new MoneyValue { Amount = 200, Display = "200" }, EndDate = "2028-06-30" };
        var barely = WithStats(101, 40, 4.4, 9, 50);
        barely.StatGroups!.Usage.Detailed = null;
        var (service, _) = Replacements(incumbent, Youth(loanedIn, barely));

        var result = await service.FindReplacementsAsync(new ReplacementsQuery(1, Squad: "youth1", PositionGroup: "CB", MinMinutes: 0, Metrics: [Tackles, Lost]));

        Assert.True(result.IsSuccess);
        var candidate = Assert.Single(result.Value.Candidates);
        Assert.Equal(100, candidate.PlayerId);
        Assert.Equal("fullContract", candidate.WageBasis);
        Assert.Equal(0.2, candidate.WageVsIncumbent);
        Assert.Contains(result.Value.Warnings, w => w.Contains("1 player(s) of the squad are left out: the game has no detailed season numbers"));
        Assert.DoesNotContain(result.Value.Warnings, w => w.Contains("under 0 "));
    }

    [Fact]
    public async Task The_first_team_chosen_as_candidate_squad_is_not_called_another_squad()
    {
        var incumbent = WithStats(1, 2000, 4, 10, 1000);
        var squads = Substitute.For<ISquadService>();
        squads.GetSquadAsync(default, default, default, default, default, default, default, default).ReturnsForAnyArgs(
            Result.Ok(new Squad { TeamName = "Ituano", Players = [incumbent, WithStats(100, 1200, 4.4, 9, 100)] }));
        var percentiles = Substitute.For<IPercentilesService>();
        var service = new ReplacementsService(squads, percentiles, Substitute.For<IScoutingService>());

        var result = await service.FindReplacementsAsync(new ReplacementsQuery(1, Squad: "first", PositionGroup: "CB", Metrics: [Tackles, Lost]));

        Assert.True(result.IsSuccess);
        Assert.DoesNotContain(result.Value.Warnings, w => w.Contains("another squad"));
    }

    // ---- get_function_scores

    [Fact]
    public async Task Function_scores_of_a_squad_pool_read_that_squad_and_a_squad_without_the_squad_pool_is_refused()
    {
        var squads = Substitute.For<ISquadService>();
        squads.GetSquadAsync(default, default, default, default, default, default, default, default).ReturnsForAnyArgs(
            Result.Ok(Youth(WithStats(100, 1500, 3, 3), WithStats(101, 1500, 4, 4), WithStats(102, 1500, 5, 5))));
        var service = new FunctionScoresService(
            new PercentilesService(Substitute.For<ITeamsGameClient>(), Substitute.For<IPlayerLeagueGameClient>(), new PeerPoolCache(), squads), squads, Substitute.For<IScoutingService>());
        var profile = new Dictionary<string, double> { [Tackles] = 1 };

        var scored = await service.GetScoresAsync(new FunctionScoresQuery(profile, Pool: "squad", Squad: "youth1", MinMinutes: 0));

        Assert.True(scored.IsSuccess, string.Join("; ", scored.Errors.Select(e => e.Message)));
        Assert.Equal(3, scored.Value.Players.Count);
        Assert.Contains(squads.ReceivedCalls(), c => SquadArg(c) == "youth1");
        Assert.Contains("season numbers may count the whole club", scored.Value.Warnings);

        var wrong = await service.GetScoresAsync(new FunctionScoresQuery(profile, Pool: "league", Squad: "youth1"));
        Assert.True(wrong.HasError<ValidationError>());
    }
}
