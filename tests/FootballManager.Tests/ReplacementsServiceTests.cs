using FluentResults;
using FootballManager.Api.Mappings;
using FootballManager.Api.Responses.Replacements;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Application.Services;
using FootballManager.Domain.Common;
using FootballManager.Domain.Percentiles;
using FootballManager.Domain.Players;
using FootballManager.Domain.Replacements;
using FootballManager.Domain.Scouting;
using FootballManager.Domain.Tactics;
using FootballManager.Domain.Teams;
using Mapster;
using NSubstitute;

namespace FootballManager.Tests;

// The replacement audit (#116): who gives at least X% of the incumbent's per-90 production for a lower wage. What is checked is
// the production ratio (per stat, capped, averaged), the cost confidence (known / estimated / unknown), the cost filter and
// that only ratios are made of the money.
public class ReplacementsServiceTests
{
    static ReplacementsServiceTests()
    {
        MapsterSetup.Ensure();
    }

    // Three centre-midfield stats: two where more is better, one (possession lost) where less is.
    private static readonly (string Key, bool Lower)[] Stats =
    [
        ("progressivePassesPer90", false), ("tacklesCompletedPer90", false), ("possessionLostPer90", true)
    ];

    private static PlayerContract Contract(decimal? wage, decimal? full = null, string? end = "2028-06-30") => new()
    {
        EndDate = end,
        Wage = wage is null ? null : new MoneyValue { Amount = wage, Display = $"{wage}m R$ p/m" },
        FullWage = full is null ? null : new MoneyValue { Amount = full, Display = $"{full}m R$ p/m" },
        Value = "5M - 7M"
    };

    private static Player Incumbent(decimal? wage = 1000, int id = 1)
    {
        return new Player
        {
            Id = id,
            Name = "Incumbent",
            Age = 29,
            PositionCodes = [PitchPosition.MC],
            Contract = Contract(wage, null, "2027-12-31"),
            StatGroups = new PlayerSeasonDetail { Usage = new PlayerUsage { Minutes = 2000, Detailed = true } }
        };
    }

    private static PeerMetricsPlayer Peer(
        int id, double? a, double? b, double? lost, decimal? wage, decimal? full = null, int? age = 26, bool unanswered = false, string name = "")
    {
        return new PeerMetricsPlayer
        {
            PlayerId = id,
            Name = name.Length > 0 ? name : $"Peer {id}",
            Age = age,
            Team = "Rival",
            TeamId = 7,
            Minutes = 1800,
            Values = [a, b, lost],
            Percentiles = [60, 60, 60],
            PerformanceScore = 60,
            Contract = Contract(wage, full),
            ClubWageUnanswered = unanswered
        };
    }

    // The incumbent does 4 progressive passes, 2 tackles and loses the ball 10 times per 90.
    private static PeerMetrics Pool(params PeerMetricsPlayer[] players)
    {
        var pool = new PeerMetrics { Competition = "Liga", Date = "2027-01-15", MinMinutes = 900, PositionGroup = PositionGroup.CM };
        pool.Metrics.AddRange(Stats.Select(s => new PeerMetricInfo { Key = s.Key, Group = "g", LowerIsBetter = s.Lower }));
        pool.Reference = new PeerMetricsPlayer { PlayerId = 1, Name = "Incumbent", Values = [4, 2, 10], Percentiles = [70, 70, 70], PerformanceScore = 70 };
        pool.Players.AddRange(players);
        return pool;
    }

    private sealed record Fakes(ISquadService Squad, IPercentilesService Percentiles, IScoutingService Scouting);

    private static (ReplacementsService Service, Fakes Fakes) Service(Player incumbent, PeerMetrics? pool = null, params Player[] others)
    {
        var squad = Substitute.For<ISquadService>();
        squad.GetSquadAsync(default, default, default, default, default, default, default, default)
            .ReturnsForAnyArgs(Result.Ok(new Squad { TeamName = "Real Vilanova", Players = [incumbent, .. others] }));

        var percentiles = Substitute.For<IPercentilesService>();
        percentiles.GetPeerMetricsAsync(default!, default).ReturnsForAnyArgs(Result.Ok(pool ?? Pool()));

        var scouting = Substitute.For<IScoutingService>();
        var fakes = new Fakes(squad, percentiles, scouting);
        return (new ReplacementsService(squad, percentiles, scouting), fakes);
    }

    [Fact]
    public void A_stat_ratio_is_the_candidates_over_the_incumbents_and_flipped_where_less_is_better_and_capped()
    {
        Assert.Equal(1.0, ReplacementsService.Ratio(false, 4, 4));
        Assert.Equal(0.5, ReplacementsService.Ratio(false, 4, 2));
        Assert.Equal(1.5, ReplacementsService.Ratio(false, 4, 40));
        Assert.Equal(0, ReplacementsService.Ratio(false, 4, -1));
        Assert.Equal(1.25, ReplacementsService.Ratio(true, 10, 8));
        Assert.Equal(0.5, ReplacementsService.Ratio(true, 10, 20));
        Assert.Equal(1.5, ReplacementsService.Ratio(true, 10, 0));
    }

    [Fact]
    public async Task Candidates_with_enough_production_and_a_lower_known_wage_are_listed_with_ratios_only()
    {
        var (service, _) = Service(Incumbent(1000), Pool(
            Peer(10, 4, 2, 10, 400),     // the same production, 40% of the wage
            Peer(11, 3.6, 1.8, 10, 500), // 90% on two stats, 100% on the third: 93.3
            Peer(12, 2, 1, 10, 300),     // 66.7: under 90
            Peer(13, 5, 3, 8, 1500)));   // better, but costs more

        var audit = (await service.FindReplacementsAsync(new ReplacementsQuery(1))).Value;

        Assert.Equal(["Peer 10", "Peer 11"], audit.Candidates.Select(c => c.Name));
        Assert.Equal(4, audit.CandidatesRead);
        Assert.Equal(4, audit.Comparable);
        Assert.Equal(3, audit.Qualified);
        Assert.Equal(2, audit.Matching);

        var first = audit.Candidates[0];
        Assert.Equal(1, first.Rank);
        Assert.Equal(100, first.ProductionRatio);
        Assert.Equal(0.4, first.WageVsIncumbent);
        Assert.Equal("known", first.CostConfidence);
        Assert.Equal("club", first.WageBasis);
        Assert.Equal("400m R$ p/m", first.Wage!.Display);
        Assert.Equal(3, first.MetricsCompared);
        Assert.Equal(first.MetricRatios.Min(r => r.Ratio), first.MinMetricRatio);
        Assert.True(audit.Candidates[1].MinMetricRatio < 1);
        Assert.Equal(93.3, audit.Candidates[1].ProductionRatio);
        Assert.Equal(1000, audit.Incumbent.Wage!.Amount);
        Assert.Equal(70, audit.Incumbent.PerformanceScore);
    }

    [Fact]
    public async Task The_production_cut_is_a_parameter()
    {
        var (service, _) = Service(Incumbent(1000), Pool(Peer(10, 3.6, 1.8, 10, 400), Peer(11, 2, 1, 10, 300)));

        var strict = (await service.FindReplacementsAsync(new ReplacementsQuery(1, MinProduction: 95))).Value;
        var loose = (await service.FindReplacementsAsync(new ReplacementsQuery(1, MinProduction: 60))).Value;

        Assert.Empty(strict.Candidates);
        Assert.Equal(["Peer 10", "Peer 11"], loose.Candidates.Select(c => c.Name));
        Assert.Equal(60, loose.MinProduction);
    }

    [Fact]
    public async Task A_candidate_whose_cost_is_unknown_is_counted_and_left_out_unless_asked_for_and_never_gets_a_ratio()
    {
        var (service, _) = Service(Incumbent(1000), Pool(
            Peer(10, 4, 2, 10, 400),
            Peer(11, 4.4, 2.2, 9, wage: null),                       // no wage at all
            Peer(12, 4, 2, 10, wage: null, full: 300, unanswered: true))); // the club's wage unanswered: not N/D

        var hidden = (await service.FindReplacementsAsync(new ReplacementsQuery(1))).Value;
        var shown = (await service.FindReplacementsAsync(new ReplacementsQuery(1, IncludeUnknownCost: true))).Value;

        Assert.Equal(["Peer 10"], hidden.Candidates.Select(c => c.Name));
        Assert.Equal(2, hidden.LeftOutUnknownCost);
        Assert.Contains(hidden.Warnings, w => w.Contains("fog of war", StringComparison.Ordinal));

        Assert.Equal(["Peer 10", "Peer 11", "Peer 12"], shown.Candidates.Select(c => c.Name));
        Assert.All(shown.Candidates.Skip(1), c =>
        {
            Assert.Equal("unknown", c.CostConfidence);
            Assert.Null(c.WageVsIncumbent);
            Assert.Null(c.Wage);
        });
    }

    [Fact]
    public async Task Without_a_club_wage_the_whole_contracts_wage_stands_in_and_is_flagged()
    {
        var (service, _) = Service(Incumbent(1000), Pool(Peer(10, 4, 2, 10, wage: null, full: 500)));

        var candidate = Assert.Single((await service.FindReplacementsAsync(new ReplacementsQuery(1))).Value.Candidates);

        Assert.Equal("known", candidate.CostConfidence);
        Assert.Equal("fullContract", candidate.WageBasis);
        Assert.Equal(0.5, candidate.WageVsIncumbent);
    }

    [Fact]
    public async Task Ranking_is_by_production_or_by_cost_with_unknown_costs_last()
    {
        var (service, _) = Service(Incumbent(1000), Pool(
            Peer(10, 4, 2, 10, 900),     // 100, 0.9
            Peer(11, 4.8, 2.4, 8, 700),  // best production, 0.7
            Peer(12, 4, 2, 10, 200),     // 100, cheapest
            Peer(13, 6, 3, 5, wage: null)));

        var byProduction = (await service.FindReplacementsAsync(new ReplacementsQuery(1, IncludeUnknownCost: true))).Value;
        var byCost = (await service.FindReplacementsAsync(new ReplacementsQuery(1, IncludeUnknownCost: true, RankBy: "cost"))).Value;

        Assert.Equal(["Peer 11", "Peer 12", "Peer 10", "Peer 13"], byProduction.Candidates.Select(c => c.Name));
        Assert.Equal(["Peer 12", "Peer 11", "Peer 10", "Peer 13"], byCost.Candidates.Select(c => c.Name));
        Assert.Equal([1, 2, 3, 4], byCost.Candidates.Select(c => c.Rank));
    }

    [Fact]
    public async Task The_wage_ratio_limit_the_age_and_the_limit_cut_the_list()
    {
        var (service, _) = Service(Incumbent(1000), Pool(
            Peer(10, 4, 2, 10, 900, age: 20), Peer(11, 4, 2, 10, 600, age: 33), Peer(12, 4, 2, 10, 300, age: 25), Peer(13, 4, 2, 10, 100, age: 27)));

        var cheap = (await service.FindReplacementsAsync(new ReplacementsQuery(1, MaxWageRatio: 0.5))).Value;
        var young = (await service.FindReplacementsAsync(new ReplacementsQuery(1, MaxAge: 28))).Value;
        var one = (await service.FindReplacementsAsync(new ReplacementsQuery(1, Limit: 1, RankBy: "cost"))).Value;

        Assert.Equal(["Peer 12", "Peer 13"], cheap.Candidates.Select(c => c.Name).Order());
        Assert.DoesNotContain(young.Candidates, c => c.Name == "Peer 11");
        Assert.Equal("Peer 13", Assert.Single(one.Candidates).Name);
        Assert.Equal(4, one.Matching);
    }

    [Fact]
    public async Task A_stat_the_incumbent_has_nothing_in_or_no_peer_varies_in_is_not_compared()
    {
        var pool = Pool(Peer(10, 4, 2, 10, 400));
        pool.Reference!.Values = [4, 0, 10];
        pool.Metrics[2].AllEqual = true;
        var (service, _) = Service(Incumbent(1000), pool);

        var audit = (await service.FindReplacementsAsync(new ReplacementsQuery(1))).Value;

        Assert.Equal([true, false, false], audit.Metrics.Select(m => m.Used));
        Assert.Contains("isn't above 0", audit.Metrics[1].Reason);
        Assert.Contains("same value", audit.Metrics[2].Reason);
        Assert.Equal(1, Assert.Single(audit.Candidates).MetricsCompared);
    }

    [Fact]
    public async Task A_candidate_without_half_of_the_stats_is_not_comparable()
    {
        var (service, _) = Service(Incumbent(1000), Pool(Peer(10, 4, null, null, 400), Peer(11, 4, 2, null, 400), Peer(12, 4, 2, 10, 400)));

        var audit = (await service.FindReplacementsAsync(new ReplacementsQuery(1))).Value;

        // With 3 stats compared a candidate needs all 3 (the rule: half, and 3 when there are 3 or more).
        Assert.Equal(3, audit.CandidatesRead);
        Assert.Equal(1, audit.Comparable);
        Assert.Equal("Peer 12", Assert.Single(audit.Candidates).Name);
    }

    [Fact]
    public async Task The_users_own_players_are_never_candidates()
    {
        var teammate = Incumbent(500, id: 2);
        teammate.Name = "Teammate";
        var (service, _) = Service(Incumbent(1000), Pool(Peer(2, 4, 2, 10, 400, name: "Teammate"), Peer(10, 4, 2, 10, 400)), teammate);

        var audit = (await service.FindReplacementsAsync(new ReplacementsQuery(1))).Value;

        Assert.Equal(["Peer 10"], audit.Candidates.Select(c => c.Name));
    }

    [Fact]
    public async Task Without_an_incumbent_wage_no_cost_is_compared_and_it_says_so()
    {
        var (service, _) = Service(Incumbent(wage: null), Pool(Peer(10, 4, 2, 10, 400), Peer(11, 4, 2, 10, wage: null)));

        var audit = (await service.FindReplacementsAsync(new ReplacementsQuery(1))).Value;

        Assert.Equal(2, audit.Candidates.Count);
        Assert.All(audit.Candidates, c => Assert.Null(c.WageVsIncumbent));
        Assert.Contains(audit.Warnings, w => w.Contains("no cost can be compared", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_player_outside_the_squad_or_a_bad_parameter_is_refused()
    {
        var (service, _) = Service(Incumbent());

        Assert.True((await service.FindReplacementsAsync(new ReplacementsQuery(99))).HasError<ValidationError>());
        Assert.True((await service.FindReplacementsAsync(new ReplacementsQuery(1, MinProduction: 10))).HasError<ValidationError>());
        Assert.True((await service.FindReplacementsAsync(new ReplacementsQuery(1, RankBy: "luck"))).HasError<ValidationError>());
        Assert.True((await service.FindReplacementsAsync(new ReplacementsQuery(1, Limit: 99))).HasError<ValidationError>());
        Assert.True((await service.FindReplacementsAsync(new ReplacementsQuery(1, PositionGroup: "XX"))).HasError<ValidationError>());
        Assert.True((await service.FindReplacementsAsync(new ReplacementsQuery(1, Metrics: ["savesTotal"]))).HasError<ValidationError>());
        Assert.True((await service.FindReplacementsAsync(new ReplacementsQuery(1, MaxWageRatio: 5))).HasError<ValidationError>());
    }

    [Fact]
    public async Task The_incumbents_group_and_the_competition_are_passed_to_the_peer_read()
    {
        var (service, fakes) = Service(Incumbent(), Pool(Peer(10, 4, 2, 10, 400)));

        await service.FindReplacementsAsync(new ReplacementsQuery(1, Competition: "Bundesliga", PositionGroup: "DM", MinMinutes: 500, Metrics: ["tacklesCompletedPer90"]));

        await fakes.Percentiles.Received(1).GetPeerMetricsAsync(
            Arg.Is<PeerMetricsQuery>(q => q.Group == PositionGroup.DM && q.Competition == "Bundesliga" && q.MinMinutes == 500
                                         && q.Reference!.Id == 1 && q.Metrics!.Single() == "tacklesCompletedPer90"),
            Arg.Any<CancellationToken>());
    }

    // ---- scouting sources: the cost is the contract's wage when the game shows it, else the midpoint of the scouts' range

    private static void SetStats(PlayerSeasonDetail detail, double progressive, double tackles, double lost)
    {
        foreach (var (stat, value) in new[] { ("progressivePassesPer90", progressive), ("tacklesCompletedPer90", tackles), ("possessionLostPer90", lost) })
        {
            var group = PlayerStatKeys.Resolve(stat)!.Group!.Value;

            if (!detail.Groups.TryGetValue(group, out var values))
            {
                detail.Groups[group] = values = [];
            }

            values[PlayerStatKeys.Names[group].First(n => n.Equals(stat, StringComparison.OrdinalIgnoreCase))] = value;
        }
    }

    private static ScoutedPlayer Scouted(
        int id, double a, double b, double lost, PlayerContract? contract = null, decimal? low = null, decimal? high = null, PitchPosition position = PitchPosition.MC,
        bool detailed = true)
    {
        var detail = new PlayerSeasonDetail { Usage = new PlayerUsage { Minutes = 1500, Detailed = detailed } };
        SetStats(detail, a, b, lost);

        return new ScoutedPlayer
        {
            Id = id,
            Name = $"Scouted {id}",
            Age = 24,
            Club = "Far FC",
            BestPosition = new TacticalPosition(position),
            StatGroups = detail,
            Contract = contract,
            MinWage = low is null ? null : new MoneyValue { Amount = low, Display = $"{low}" },
            MaxWage = high is null ? null : new MoneyValue { Amount = high, Display = $"{high}" },
            Wage = low is null ? null : $"{low}m R$ p/m - {high}m R$ p/m"
        };
    }

    private static Player IncumbentWithStats()
    {
        var player = Incumbent(1000);
        SetStats(player.StatGroups!, 4, 2, 10);
        return player;
    }

    [Fact]
    public async Task A_scouted_players_cost_is_known_from_his_contract_else_estimated_from_the_scouts_range_else_unknown()
    {
        var (service, fakes) = Service(IncumbentWithStats());
        fakes.Scouting.GetPlayersAsync(default, default, default, default, default, default, default, default, default, default, default, default, default)
            .ReturnsForAnyArgs(Result.Ok(new ScoutedPlayerList
            {
                Players =
                [
                    Scouted(10, 4, 2, 10, Contract(300), 400, 600),             // the contract wins over the range
                    Scouted(11, 4, 2, 10, Contract(null), 400, 600),            // estimated: midpoint 500
                    Scouted(12, 4, 2, 10, Contract(null)),                      // unknown
                    Scouted(13, 4, 2, 10, Contract(null), 800, 1400),           // estimated 1100: dearer, out
                    Scouted(14, 4, 2, 10, Contract(100), position: PitchPosition.DC), // another group
                    Scouted(15, 4, 2, 10, Contract(100), detailed: false)       // no tracked season numbers
                ],
                Total = 6
            }));

        var audit = (await service.FindReplacementsAsync(new ReplacementsQuery(1, ReplacementSource.Shortlist, IncludeUnknownCost: true, RankBy: "cost"))).Value;

        Assert.Equal(ReplacementSource.Shortlist, audit.Source);
        Assert.Equal(["Scouted 10", "Scouted 11", "Scouted 12"], audit.Candidates.Select(c => c.Name));
        Assert.Equal(["known", "estimated", "unknown"], audit.Candidates.Select(c => c.CostConfidence));
        Assert.Equal(0.3, audit.Candidates[0].WageVsIncumbent);
        Assert.Equal("scoutRangeMidpoint", audit.Candidates[1].WageBasis);
        Assert.Equal(500, audit.Candidates[1].Wage!.Amount);
        Assert.Equal(0.5, audit.Candidates[1].WageVsIncumbent);
        Assert.Equal("400m R$ p/m - 600m R$ p/m", audit.Candidates[1].WageRange);
        Assert.Null(audit.Candidates[2].WageVsIncumbent);
        Assert.Equal(4, audit.CandidatesRead);
        Assert.Contains(audit.Warnings, w => w.Contains("estimated", StringComparison.Ordinal));
        Assert.Contains(audit.Warnings, w => w.Contains("look cheaper", StringComparison.Ordinal));
        Assert.Contains(audit.Warnings, w => w.Contains("aren't level-adjusted", StringComparison.Ordinal));
        Assert.Contains(audit.Warnings, w => w.Contains("best in", StringComparison.Ordinal));
        Assert.Contains(audit.Warnings, w => w.Contains("no detailed season numbers", StringComparison.Ordinal));
        await fakes.Percentiles.DidNotReceiveWithAnyArgs().GetPeerMetricsAsync(default!, default);
        await fakes.Scouting.Received(1).GetPlayersAsync(
            ScoutingSource.Shortlist, null, FocusPool.Recommended, false, false, false, 100, Arg.Any<IReadOnlyCollection<string>>(), 900, null, null, true,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_scouted_teammate_of_the_user_is_not_a_candidate()
    {
        var (service, fakes) = Service(IncumbentWithStats(), null, Incumbent(id: 10));
        fakes.Scouting.GetPlayersAsync(default, default, default, default, default, default, default, default, default, default, default, default, default)
            .ReturnsForAnyArgs(Result.Ok(new ScoutedPlayerList
            {
                Players = [Scouted(10, 4, 2, 10, Contract(300)), Scouted(11, 4, 2, 10, Contract(300))],
                Total = 2
            }));

        var audit = (await service.FindReplacementsAsync(new ReplacementsQuery(1, ReplacementSource.Shortlist))).Value;

        Assert.Equal(["Scouted 11"], audit.Candidates.Select(c => c.Name));
        Assert.Equal(1, audit.CandidatesRead);
    }

    [Fact]
    public async Task A_team_relative_metric_is_refused_for_scouting_sources_but_not_for_the_league()
    {
        var (service, _) = Service(IncumbentWithStats());

        var refused = await service.FindReplacementsAsync(new ReplacementsQuery(1, ReplacementSource.Shortlist, Metrics: ["relativeDefensiveActions"]));
        var league = await service.FindReplacementsAsync(new ReplacementsQuery(1, Metrics: ["relativeDefensiveActions"]));

        Assert.True(refused.HasError<ValidationError>());
        Assert.False(league.HasError<ValidationError>());
    }

    [Fact]
    public async Task A_reference_from_another_league_and_mixed_wage_bases_are_warned_about()
    {
        var pool = Pool(Peer(10, 4, 2, 10, 400));
        pool.Reference!.TeamId = -1;
        var incumbent = Incumbent(wage: null);
        incumbent.Contract = Contract(null, full: 1000);
        var (service, _) = Service(incumbent, pool);

        var audit = (await service.FindReplacementsAsync(new ReplacementsQuery(1))).Value;

        Assert.Contains(audit.Warnings, w => w.Contains("aren't level-adjusted", StringComparison.Ordinal));
        Assert.Contains(audit.Warnings, w => w.Contains("whole contract", StringComparison.Ordinal));
        Assert.Equal(3, audit.MetricsNeeded);
        Assert.Equal(1.5, audit.MetricRatioCap);
    }

    // ---- the answer

    [Fact]
    public async Task The_response_carries_the_method_and_the_raw_unit_and_hides_empty_warnings()
    {
        var (service, _) = Service(Incumbent(1000), Pool(Peer(10, 4, 2, 10, 400)));
        var audit = (await service.FindReplacementsAsync(new ReplacementsQuery(1))).Value;

        var response = audit.Adapt<ReplacementAuditResponse>();

        Assert.Equal(MoneyValue.RawUnit, response.RawUnit);
        Assert.Equal(ReplacementAudit.Method, response.Method);
        Assert.Null(response.Warnings);
        Assert.Equal("400m R$ p/m", response.Candidates[0].Wage!.Display);
        Assert.Null(response.Metrics[0].LowerIsBetter);
        Assert.True(response.Metrics[2].LowerIsBetter);
        Assert.Equal(0.4, response.Candidates[0].WageVsIncumbent);
    }
}
