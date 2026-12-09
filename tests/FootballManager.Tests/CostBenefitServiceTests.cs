using FluentResults;
using FootballManager.Api.Mappings;
using FootballManager.Api.Responses.CostBenefit;
using FootballManager.Application.Services;
using FootballManager.Domain.Common;
using FootballManager.Domain.CostBenefit;
using FootballManager.Domain.Percentiles;
using FootballManager.Domain.Players;
using Mapster;
using NSubstitute;

namespace FootballManager.Tests;

// Squad cost-benefit (#60): performance from the percentiles beside the squad's own wage and contract. The raw money
// unit is unconfirmed, so what's checked is that only ratios are made and that missing wages give no ratio at all.
public class CostBenefitServiceTests
{
    static CostBenefitServiceTests()
    {
        MapsterSetup.Ensure();
    }

    private static Player Squad(int id, string name, int age, decimal? wage, string? end, bool incomplete = false, bool clubWageUnanswered = false)
    {
        return new Player
        {
            Id = id,
            Name = name,
            Age = age,
            ContractIncomplete = incomplete,
            ClubWageUnanswered = clubWageUnanswered,
            Contract = new PlayerContract
            {
                EndDate = end,
                Wage = wage is null ? null : new MoneyValue { Amount = wage, Display = $"{wage}m R$ p/m" },
                Value = "40K € - 55K €"
            }
        };
    }

    private static PlayerPercentiles Ranked(int id, params double?[] percentiles)
    {
        return RankedIn(id, PositionGroup.CM, percentiles);
    }

    private static PlayerPercentiles RankedIn(int id, PositionGroup group, params double?[] percentiles)
    {
        var player = new PlayerPercentiles { PlayerId = id, Name = "x", PositionGroup = group, Minutes = 1200 };
        player.Metrics.AddRange(percentiles.Select((p, i) => new PercentileMetric { Key = $"m{i}", Group = "g", Percentile = p }));
        return player;
    }

    private static CostBenefitService Service(List<Player> players, params PlayerPercentiles[] ranked)
    {
        var squad = Substitute.For<ISquadService>();
        squad.GetSquadAsync(default, default, default, default, default, default, default, default)
            .ReturnsForAnyArgs(Result.Ok(new Squad { TeamName = "Real Vilanova", Players = players }));

        var percentiles = Substitute.For<IPercentilesService>();
        percentiles.GetPercentilesForManyAsync(default!, default).ReturnsForAnyArgs(_ =>
        {
            var report = new PercentileReport { Competition = "Serie B", Date = "2027-01-15", MinMinutes = 900 };
            report.Players.AddRange(ranked);
            return Result.Ok(report);
        });

        return new CostBenefitService(squad, percentiles);
    }

    [Fact]
    public async Task Performance_is_the_mean_percentile_and_cost_is_a_ratio_to_the_squad_median_wage()
    {
        var service = Service(
            [Squad(1, "A", 27, 100, "2028-01-15"), Squad(2, "B", 31, 200, "2027-06-30"), Squad(3, "C", 20, 400, null)],
            Ranked(1, 80, 60), Ranked(2, 50, 70, 90), Ranked(3, 40));

        var report = (await service.GetSquadCostBenefitAsync(new CostBenefitQuery())).Value;

        Assert.Equal(200, report.SquadMedianWage!.Amount);
        Assert.Null(report.SquadMedianWage.Display);

        var a = report.Players.Single(p => p.PlayerId == 1);
        Assert.Equal(70, a.PerformanceScore);
        Assert.Equal(2, a.MetricsUsed);
        Assert.Equal(0.5, a.WageVsSquadMedian);
        Assert.Null(a.WagePercentileInSquad);
        Assert.Null(a.ValueGap);
        Assert.Equal("100m R$ p/m", a.Wage!.Display);
        Assert.Equal("known", a.CostConfidence);
        Assert.Equal("peak", a.AgeStage);

        var c = report.Players.Single(p => p.PlayerId == 3);
        Assert.Equal(2, c.WageVsSquadMedian);
        Assert.Equal("young", c.AgeStage);
    }

    [Fact]
    public async Task A_player_without_a_wage_or_with_a_half_sent_contract_has_no_ratios()
    {
        var service = Service(
            [Squad(1, "A", 27, 100, null), Squad(2, "Amateur", 19, 0, null), Squad(3, "NoWage", 25, null, null), Squad(4, "Half", 30, null, null, incomplete: true, clubWageUnanswered: true)],
            Ranked(1, 60), Ranked(2, 60), Ranked(3, 60), Ranked(4, 60));

        var report = (await service.GetSquadCostBenefitAsync(new CostBenefitQuery())).Value;

        Assert.Equal(100, report.SquadMedianWage!.Amount);

        foreach (var id in new[] { 2, 3, 4 })
        {
            var player = report.Players.Single(p => p.PlayerId == id);
            Assert.Equal("unknown", player.CostConfidence);
            Assert.Null(player.WageVsSquadMedian);
            Assert.Null(player.ValueGap);
            Assert.Null(player.WagePercentileInSquad);
            Assert.Equal(60, player.PerformanceScore);
        }
    }

    [Fact]
    public async Task No_known_wage_in_the_squad_gives_no_median_and_a_warning()
    {
        var service = Service([Squad(1, "A", 27, null, null)], Ranked(1, 60));

        var report = (await service.GetSquadCostBenefitAsync(new CostBenefitQuery())).Value;

        Assert.Null(report.SquadMedianWage);
        Assert.Contains(report.Warnings, w => w.Contains("no cost ratio"));
    }

    [Fact]
    public async Task A_player_the_percentiles_dont_cover_has_no_score_and_says_why()
    {
        var excluded = new PlayerPercentiles { PlayerId = 2, Name = "B", Minutes = 100, Excluded = "100 minutes this season, under the 900 asked for." };
        var service = Service([Squad(1, "A", 27, 100, null), Squad(2, "B", 22, 100, null), Squad(3, "C", 22, 100, null)], Ranked(1, 60), excluded);

        var report = (await service.GetSquadCostBenefitAsync(new CostBenefitQuery())).Value;

        var b = report.Players.Single(p => p.PlayerId == 2);
        Assert.Null(b.PerformanceScore);
        Assert.Null(b.ValueGap);
        Assert.Equal(excluded.Excluded, b.PerformanceNote);
        Assert.NotNull(b.WageVsSquadMedian);

        var c = report.Players.Single(p => p.PlayerId == 3);
        Assert.Null(c.PerformanceScore);
        Assert.Contains("Not among the clubs", c.PerformanceNote);
    }

    [Fact]
    public async Task Players_asked_for_are_narrowed_but_the_median_stays_the_whole_squads()
    {
        var service = Service([Squad(1, "A", 27, 100, null), Squad(2, "B", 27, 300, null), Squad(3, "C", 27, 500, null)], Ranked(1, 60));

        var report = (await service.GetSquadCostBenefitAsync(new CostBenefitQuery(Players: [1, 99]))).Value;

        Assert.Single(report.Players);
        Assert.Equal(300, report.SquadMedianWage!.Amount);
        Assert.Contains(report.Warnings, w => w.Contains("99"));
    }

    [Theory]
    [InlineData("2027-01-15", "2027-07-15", 6)]
    [InlineData("2027-01-15", "2027-07-14", 5)]
    [InlineData("2027-01-31", "2027-02-28", 0)]
    [InlineData("2027-01-15", "2027-01-15", 0)]
    [InlineData("2027-01-15", "2026-12-31", 0)]
    [InlineData("2027-01-15", "2029-01-15", 24)]
    public void Months_left_are_whole_months_and_never_negative(string from, string to, int expected)
    {
        Assert.Equal(expected, CostBenefitService.MonthsBetween(DateOnly.Parse(from), DateOnly.Parse(to)));
    }

    [Fact]
    public async Task A_contract_ending_within_six_months_is_expiring_soon()
    {
        var service = Service(
            [Squad(1, "Soon", 30, 100, "2027-06-30"), Squad(2, "Later", 30, 100, "2028-06-30"), Squad(3, "Open", 30, 100, null)],
            Ranked(1, 60), Ranked(2, 60), Ranked(3, 60));

        var report = (await service.GetSquadCostBenefitAsync(new CostBenefitQuery())).Value;

        Assert.Equal(5, report.Players[0].ContractMonthsLeft);
        Assert.True(report.Players[0].ExpiringSoon);
        Assert.False(report.Players[1].ExpiringSoon);
        Assert.Null(report.Players[2].ContractMonthsLeft);
        Assert.Null(report.Players[2].ExpiringSoon);
    }

    [Theory]
    [InlineData(21, "young")]
    [InlineData(22, "developing")]
    [InlineData(23, "developing")]
    [InlineData(24, "peak")]
    [InlineData(29, "peak")]
    [InlineData(30, "veteran")]
    [InlineData(32, "veteran")]
    [InlineData(33, "late")]
    public void Age_stages_follow_the_documented_bands(int age, string stage)
    {
        Assert.Equal(stage, AgeStages.Of(age));
    }

    [Fact]
    public async Task A_player_without_a_club_wage_costs_his_whole_contracts_wage_and_is_flagged()
    {
        var players = new List<Player> { Squad(1, "A", 27, 300, null), Squad(2, "B", 27, 700, null), Squad(3, "Hugo", 27, null, null) };
        players[2].Contract!.FullWage = new MoneyValue { Amount = 500, Display = "15m R$ p/m" };
        players[0].Contract!.FullWage = new MoneyValue { Amount = 900, Display = "25m R$ p/m" };
        var service = Service(players, Ranked(1, 50), Ranked(2, 50), Ranked(3, 50));

        var report = (await service.GetSquadCostBenefitAsync(new CostBenefitQuery())).Value;

        Assert.Equal("club", report.Players[0].WageBasis);
        Assert.Equal(300m, report.Players[0].Wage!.Amount);
        Assert.Equal("fullContract", report.Players[2].WageBasis);
        Assert.Equal(500m, report.Players[2].Wage!.Amount);
        Assert.Equal("known", report.Players[2].CostConfidence);
        Assert.Equal(500m, report.SquadMedianWage!.Amount);
        Assert.Contains(report.Warnings, w => w.Contains("Hugo") && w.Contains("fullContract"));
        Assert.Equal("fullContract", report.Adapt<SquadCostBenefitResponse>().Players[2].WageBasis);
    }

    [Fact]
    public async Task A_good_club_wage_counts_even_when_other_contract_values_are_pending()
    {
        var players = new List<Player> { Squad(1, "A", 27, 300, null, incomplete: true), Squad(2, "B", 27, 700, null) };
        var service = Service(players, Ranked(1, 50), Ranked(2, 50));

        var report = (await service.GetSquadCostBenefitAsync(new CostBenefitQuery())).Value;

        Assert.Equal("club", report.Players[0].WageBasis);
        Assert.Equal("known", report.Players[0].CostConfidence);
    }

    [Fact]
    public async Task A_pending_club_wage_is_unknown_even_when_the_full_wage_is_there()
    {
        var players = new List<Player> { Squad(1, "A", 27, 300, null), Squad(2, "Pending", 27, null, null, clubWageUnanswered: true) };
        players[1].Contract!.FullWage = new MoneyValue { Amount = 500 };
        var service = Service(players, Ranked(1, 50), Ranked(2, 50));

        var report = (await service.GetSquadCostBenefitAsync(new CostBenefitQuery())).Value;

        Assert.Equal("unknown", report.Players[1].CostConfidence);
        Assert.Null(report.Players[1].WageBasis);
    }

    [Fact]
    public async Task A_player_with_neither_wage_stays_unknown()
    {
        var players = new List<Player> { Squad(1, "A", 27, 300, null), Squad(2, "B", 27, null, null) };
        var service = Service(players, Ranked(1, 50), Ranked(2, 50));

        var report = (await service.GetSquadCostBenefitAsync(new CostBenefitQuery())).Value;

        Assert.Equal("unknown", report.Players[1].CostConfidence);
        Assert.Null(report.Players[1].WageBasis);
        Assert.Null(report.Players[1].WageVsSquadMedian);
    }

    [Fact]
    public async Task The_response_states_the_raw_unit_and_the_method_and_rounds_ratios()
    {
        var service = Service([Squad(1, "A", 27, 300, "2028-01-15"), Squad(2, "B", 27, 700, null)], Ranked(1, 33.33333), Ranked(2, 60));

        var report = (await service.GetSquadCostBenefitAsync(new CostBenefitQuery())).Value;
        var response = report.Adapt<SquadCostBenefitResponse>();

        Assert.Contains("pounds sterling", response.RawUnit);
        Assert.Contains("valueGap", response.Method);
        Assert.Contains("NOT itself a percentile", response.Method);
        Assert.Null(response.Warnings);

        var a = response.Players[0];
        Assert.Equal(33.3, a.PerformanceScore);
        Assert.Equal(0.6, a.WageVsSquadMedian);
        Assert.Equal("300m R$ p/m", a.Wage!.Display);
    }

    [Fact]
    public async Task A_tiny_wage_gives_a_bounded_gap_not_a_runaway_ratio()
    {
        // The median is 1000 and one wage is 1: a score / ratio would be 60 / 0.001 = 60000; the rank and the gap stay in range.
        var players = new List<Player>
        {
            Squad(1, "Tiny", 25, 1, null), Squad(2, "B", 25, 900, null), Squad(3, "C", 25, 1000, null),
            Squad(4, "D", 25, 1100, null), Squad(5, "E", 25, 5000, null)
        };
        var service = Service(players, Ranked(1, 60), Ranked(2, 50), Ranked(3, 50), Ranked(4, 50), Ranked(5, 50));

        var report = (await service.GetSquadCostBenefitAsync(new CostBenefitQuery())).Value;
        var tiny = report.Players.Single(p => p.PlayerId == 1);

        Assert.Equal(10, tiny.WagePercentileInSquad);
        Assert.Equal(80, tiny.ValueGap);
        Assert.InRange(tiny.ValueGap!.Value, -100, 100);

        var response = report.Adapt<SquadCostBenefitResponse>().Players.Single(p => p.PlayerId == 1);
        Assert.Equal(0.001, response.WageVsSquadMedian);
        Assert.Equal(80, response.ValueGap);
    }

    [Fact]
    public async Task A_stat_every_peer_shares_is_left_out_of_the_mean_and_said()
    {
        var player = RankedIn(1, PositionGroup.ST, 80, 50, 70);
        player.Metrics[1].AllEqual = true;
        var service = Service([Squad(1, "A", 27, 100, null)], player);

        var item = (await service.GetSquadCostBenefitAsync(new CostBenefitQuery())).Value.Players.Single();

        Assert.Equal(75, item.PerformanceScore);
        Assert.Equal(2, item.MetricsUsed);
        Assert.Contains("1 stat(s) left out", item.PerformanceNote);
    }

    [Fact]
    public async Task More_than_ten_players_of_mixed_groups_are_ranked_in_one_percentile_read()
    {
        var players = Enumerable.Range(1, 14).Select(i => Squad(i, $"P{i}", 25, 100 + i, null)).ToList();
        var ranked = players.Select(p => RankedIn(p.Id, p.Id % 3 == 0 ? PositionGroup.GK : p.Id % 3 == 1 ? PositionGroup.CB : PositionGroup.ST, p.Id * 5)).ToArray();

        var squad = Substitute.For<ISquadService>();
        squad.GetSquadAsync(default, default, default, default, default, default, default, default)
            .ReturnsForAnyArgs(Result.Ok(new Squad { TeamName = "Real Vilanova", Players = players }));
        var percentiles = Substitute.For<IPercentilesService>();
        percentiles.GetPercentilesForManyAsync(default!, default).ReturnsForAnyArgs(_ =>
        {
            var report = new PercentileReport { Competition = "Serie B", Date = "2027-01-15", MinMinutes = 900 };
            report.Players.AddRange(ranked);
            report.Warnings.Add("17 of 20 clubs read");
            return Result.Ok(report);
        });

        var result = (await new CostBenefitService(squad, percentiles).GetSquadCostBenefitAsync(new CostBenefitQuery())).Value;

        await percentiles.Received(1).GetPercentilesForManyAsync(Arg.Is<PercentilesQuery>(q => q.Players.Count == 14), Arg.Any<CancellationToken>());
        Assert.Equal(14, result.Players.Count);
        Assert.Single(result.Warnings, w => w.Contains("17 of 20"));
        Assert.Equal(
            [PositionGroup.CB, PositionGroup.ST, PositionGroup.GK],
            result.Players.Take(3).Select(p => p.PositionGroup!.Value));
        Assert.All(result.Players, p => Assert.NotNull(p.WagePercentileInSquad));
    }

    [Fact]
    public async Task Not_in_clubs_warning_names_only_the_players_asked_for_and_pool_warnings_stay()
    {
        var players = Enumerable.Range(1, 6).Select(i => Squad(i, $"P{i}", 25, 100 + i, null)).ToList();
        var squad = Substitute.For<ISquadService>();
        squad.GetSquadAsync(default, default, default, default, default, default, default, default)
            .ReturnsForAnyArgs(Result.Ok(new Squad { TeamName = "Real Vilanova", Players = players }));
        var percentiles = Substitute.For<IPercentilesService>();
        percentiles.GetPercentilesForManyAsync(default!, default).ReturnsForAnyArgs(_ =>
        {
            var report = new PercentileReport { Competition = "Serie B", Date = "2027-01-15", MinMinutes = 900 };
            report.Players.AddRange(players.Where(p => p.Id <= 4).Select(p => Ranked(p.Id, p.Id * 10)));
            report.NotFound.AddRange([5, 6]);
            report.Warnings.Add("17 of 20 clubs read");
            report.Warnings.Add("Not in the clubs of Serie B: 5, 6. Peers come from the clubs of one competition.");
            return Result.Ok(report);
        });
        var service = new CostBenefitService(squad, percentiles);

        var one = (await service.GetSquadCostBenefitAsync(new CostBenefitQuery([1]))).Value;
        Assert.DoesNotContain(one.Warnings, w => w.Contains("Not in the clubs"));
        Assert.Contains(one.Warnings, w => w.Contains("17 of 20"));

        var loaned = (await service.GetSquadCostBenefitAsync(new CostBenefitQuery([1, 5]))).Value;
        var warning = Assert.Single(loaned.Warnings, w => w.Contains("Not in the clubs"));
        Assert.Contains("5", warning);
        Assert.DoesNotContain("6", warning.Replace("Serie B", ""));
    }

    [Fact]
    public async Task The_best_paid_player_with_the_best_score_has_a_non_negative_gap()
    {
        // Scores bunch near 50 but the star's is the highest of the five: ranked as a score, not set against a 0-100 wage rank.
        var players = new List<Player>
        {
            Squad(1, "Star", 28, 5000, null), Squad(2, "B", 25, 400, null), Squad(3, "C", 25, 300, null),
            Squad(4, "D", 25, 200, null), Squad(5, "E", 25, 100, null)
        };
        var service = Service(players, Ranked(1, 58), Ranked(2, 55), Ranked(3, 50), Ranked(4, 48), Ranked(5, 45));

        var report = (await service.GetSquadCostBenefitAsync(new CostBenefitQuery())).Value;
        var star = report.Players.Single(p => p.PlayerId == 1);

        Assert.Equal(90, star.WagePercentileInSquad);
        Assert.Equal(90, star.PerformancePercentileInSquad);
        Assert.Equal(0, star.ValueGap);
        Assert.Equal("position group CM", star.PerformanceRankBasis);
    }

    [Fact]
    public async Task A_small_position_group_is_ranked_among_all_the_scored_players_and_the_basis_says_so()
    {
        var players = Enumerable.Range(1, 6).Select(i => Squad(i, $"P{i}", 25, 100 * i, null)).ToList();
        var service = Service(
            players,
            RankedIn(1, PositionGroup.GK, 40), RankedIn(2, PositionGroup.CB, 50), RankedIn(3, PositionGroup.CB, 60),
            RankedIn(4, PositionGroup.ST, 70), RankedIn(5, PositionGroup.ST, 80), RankedIn(6, PositionGroup.ST, 90));

        var report = (await service.GetSquadCostBenefitAsync(new CostBenefitQuery())).Value;

        Assert.All(report.Players, p => Assert.Equal("the whole squad", p.PerformanceRankBasis));
        Assert.Equal(100 * 5.5 / 6, report.Players.Single(p => p.PlayerId == 6).PerformancePercentileInSquad!.Value, 6);
    }

    [Fact]
    public async Task Fewer_than_five_scored_players_have_no_performance_rank_and_no_gap()
    {
        var service = Service([Squad(1, "A", 27, 100, null), Squad(2, "B", 27, 200, null)], Ranked(1, 60), Ranked(2, 50));

        var report = (await service.GetSquadCostBenefitAsync(new CostBenefitQuery())).Value;

        Assert.All(report.Players, p =>
        {
            Assert.Null(p.PerformancePercentileInSquad);
            Assert.Null(p.ValueGap);
        });
    }

    [Fact]
    public async Task One_player_asked_out_of_a_squad_still_gets_his_rank_and_gap_against_the_squad()
    {
        var players = Enumerable.Range(1, 7).Select(i => Squad(i, $"P{i}", 25, 100 * i, null)).ToList();
        var service = Service(players, Enumerable.Range(1, 7).Select(i => Ranked(i, 40 + i * 5)).ToArray());

        var report = (await service.GetSquadCostBenefitAsync(new CostBenefitQuery(Players: [7]))).Value;

        var best = Assert.Single(report.Players);
        Assert.Equal(7, best.PlayerId);
        Assert.Equal(100 * 6.5 / 7, best.PerformancePercentileInSquad!.Value, 6);
        Assert.Equal(best.PerformancePercentileInSquad, best.WagePercentileInSquad);
        Assert.Equal(0, best.ValueGap);
        Assert.Equal("position group CM", best.PerformanceRankBasis);
    }

    [Fact]
    public async Task A_failed_percentiles_read_is_the_tools_error()
    {
        var squad = Substitute.For<ISquadService>();
        squad.GetSquadAsync(default, default, default, default, default, default, default, default)
            .ReturnsForAnyArgs(Result.Ok(new Squad { TeamName = "Real Vilanova", Players = [Squad(1, "A", 27, 100, null)] }));
        var percentiles = Substitute.For<IPercentilesService>();
        percentiles.GetPercentilesForManyAsync(default!, default).ReturnsForAnyArgs(Result.Fail<PercentileReport>("boom"));

        var result = await new CostBenefitService(squad, percentiles).GetSquadCostBenefitAsync(new CostBenefitQuery());

        Assert.True(result.IsFailed);
    }
}
