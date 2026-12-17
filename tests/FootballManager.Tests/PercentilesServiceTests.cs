using FluentResults;
using System.Text.Json;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Application.Services;
using FootballManager.Domain.Percentiles;
using FootballManager.Domain.Players;
using FootballManager.Domain.Tactics;
using FootballManager.Domain.Teams;
using FootballManager.Infrastructure.Dtos.Players;
using FootballManager.Infrastructure.Mappings;
using Mapster;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace FootballManager.Tests;

public class PercentileMathTests
{
    [Fact]
    public void The_best_of_twenty_beats_all_the_others_and_counts_itself_as_a_tie()
    {
        var values = Enumerable.Range(1, 20).Select(v => (double)v).ToList();

        Assert.Equal(97.5, PercentileMath.Rank(values, 20, lowerIsBetter: false));
        Assert.Equal(2.5, PercentileMath.Rank(values, 1, lowerIsBetter: false));
    }

    [Fact]
    public void Ties_count_half_so_everyone_equal_is_the_fiftieth_percentile()
    {
        Assert.Equal(50, PercentileMath.Rank([3, 3, 3, 3, 3], 3, lowerIsBetter: false));
        Assert.Equal(50, PercentileMath.Rank([3, 3, 3, 3, 3], 3, lowerIsBetter: true));
    }

    [Fact]
    public void A_tie_in_the_middle_shares_the_rank()
    {
        // Beats 1 and 2 (2), ties with the other 5 and himself (1.5 of 3 equal): (2 + 1.5) / 6.
        Assert.Equal(3.5 / 6 * 100, PercentileMath.Rank([1, 2, 5, 5, 5, 9], 5, lowerIsBetter: false), 9);
    }

    [Fact]
    public void Where_less_is_better_a_lower_value_beats_a_higher_one()
    {
        var values = Enumerable.Range(1, 10).Select(v => (double)v).ToList();

        Assert.Equal(95, PercentileMath.Rank(values, 1, lowerIsBetter: true));
        Assert.Equal(5, PercentileMath.Rank(values, 10, lowerIsBetter: true));
    }

    [Fact]
    public void The_median_of_an_even_count_is_between_the_middle_two()
    {
        Assert.Equal(2.5, PercentileMath.Median([4, 1, 3, 2]));
        Assert.Equal(3, PercentileMath.Median([5, 1, 3]));
    }
}

public class PercentilesServiceTests
{
    private const string Tackles = "tacklesCompletedPer90";

    private readonly ITeamsGameClient _game = Substitute.For<ITeamsGameClient>();
    private readonly IPlayerLeagueGameClient _leagues = Substitute.For<IPlayerLeagueGameClient>();
    private readonly PeerPoolCache _cache = new();
    private readonly ISquadService _squadService = Substitute.For<ISquadService>();
    private readonly PercentilesService _service;
    private readonly Dictionary<int, List<Player>> _squads = [];
    private DateOnly? _date = new(2026, 10, 1);

    public PercentilesServiceTests()
    {
        _service = new PercentilesService(_game, _leagues, _cache, _squadService);
        // The cup has the league's two clubs too: a team is in every competition it plays.
        _game.GetCompetitionTeamsAsync(Arg.Any<CancellationToken>()).Returns(
        [
            new CompetitionTeams("Liga", [new KnownTeam(1, "Alfa", "Liga"), new KnownTeam(2, "Beta", "Liga")]),
            new CompetitionTeams("Copa", [new KnownTeam(1, "Alfa", "Copa"), new KnownTeam(2, "Beta", "Copa"), new KnownTeam(9, "Gama", "Copa")])
        ]);
        _game.GetGameDateAsync(Arg.Any<CancellationToken>()).Returns(_ => _date);
        _game.GetSquadAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(call => _squads.GetValueOrDefault(call.Arg<int>()) ?? []);
    }

    // A player whose stats are given by name; each lands in the group the catalogue puts it in.
    private static Player Peer(int id, PitchPosition position, int minutes, bool detailed = true, params (string Stat, double Value)[] stats)
    {
        var detail = new PlayerSeasonDetail
        {
            Usage = new PlayerUsage { Minutes = minutes, Detailed = minutes >= 90 ? detailed : null }
        };

        foreach (var (stat, value) in stats)
        {
            var group = PlayerStatKeys.Resolve(stat)!.Group!.Value;

            if (detailed || !FootballManager.Infrastructure.Constants.PlayerStatConstants.TrackingDependent.Contains(group))
            {
                if (!detail.Groups.TryGetValue(group, out var values))
                {
                    detail.Groups[group] = values = [];
                }

                values[PlayerStatKeys.Names[group].First(n => n.Equals(stat, StringComparison.OrdinalIgnoreCase))] = value;
            }
        }

        return new Player { Id = id, Name = $"Player {id}", PositionCodes = [position], StatGroups = detail };
    }

    // Twelve centre-backs over two clubs, tackles per 90 from 1 to 12 and possession lost from 12 down to 1.
    private void Centre_backs(int minutes = 1500)
    {
        for (var i = 1; i <= 12; i++)
        {
            var team = i <= 6 ? 1 : 2;
            _squads.TryAdd(team, []);
            _squads[team].Add(Peer(i, PitchPosition.DC, minutes, true, ("TacklesCompletedPer90", i), ("PossessionLostPer90", 13 - i)));
        }
    }

    private static PlayerPercentiles Only(Result<PercentileReport> result)
    {
        Assert.True(result.IsSuccess, string.Join("; ", result.Errors.Select(e => e.Message)));
        return Assert.Single(result.Value.Players);
    }

    private static PercentileMetric Metric(PlayerPercentiles player, string key)
    {
        return player.Metrics.Single(m => m.Key == key);
    }

    // The peer list the replacement audit picks from (#116): the group's players of the competition with each value, percentile and contract.
    [Fact]
    public async Task The_peer_metrics_list_the_groups_players_with_values_percentiles_and_contracts_and_rank_the_reference_among_them()
    {
        Centre_backs();
        _squads[1][0].Contract = new PlayerContract { Wage = new FootballManager.Domain.Common.MoneyValue { Amount = 500, Display = "5m" }, EndDate = "2028-06-30" };
        _squads[1][0].ClubWageUnanswered = true;
        var reference = _squads[2][5];

        var result = await _service.GetPeerMetricsAsync(
            new PeerMetricsQuery(PositionGroup.CB, "Liga", 900, ["tacklesCompletedPer90", "possessionLostPer90"], reference));

        Assert.True(result.IsSuccess, string.Join("; ", result.Errors.Select(e => e.Message)));
        var peers = result.Value;
        Assert.Equal(["tacklesCompletedPer90", "possessionLostPer90"], peers.Metrics.Select(m => m.Key));
        Assert.Equal([false, true], peers.Metrics.Select(m => m.LowerIsBetter));
        Assert.Equal(11, peers.Players.Count);
        Assert.DoesNotContain(peers.Players, p => p.PlayerId == reference.Id);

        // The best tackler of twelve and the one who loses the ball least (a lower number is better): 11.5 of 12 each.
        Assert.Equal([12, 1], peers.Reference!.Values);
        Assert.Equal(11.5 / 12 * 100, peers.Reference.Percentiles[0]!.Value, 6);
        Assert.Equal(11.5 / 12 * 100, peers.Reference.PerformanceScore!.Value, 6);

        var first = peers.Players.Single(p => p.PlayerId == 1);
        Assert.Equal([1, 12], first.Values);
        Assert.Equal(500, first.Contract!.Wage!.Amount);
        Assert.True(first.ClubWageUnanswered);
        Assert.Equal("Alfa", first.Team);
        Assert.Equal(1500, first.Minutes);
    }

    [Fact]
    public async Task The_peer_metrics_rank_a_reference_from_another_league_among_the_competitions_peers_and_apply_the_minutes()
    {
        Centre_backs();
        _squads[1][0] = Peer(1, PitchPosition.DC, 300, true, ("TacklesCompletedPer90", 1), ("PossessionLostPer90", 12));
        var abroad = Peer(99, PitchPosition.DC, 1500, true, ("TacklesCompletedPer90", 6.5), ("PossessionLostPer90", 6.5));

        var result = await _service.GetPeerMetricsAsync(
            new PeerMetricsQuery(PositionGroup.CB, "Liga", 900, ["tacklesCompletedPer90", "possessionLostPer90"], abroad));

        var peers = result.Value;
        Assert.Equal(11, peers.Players.Count);
        Assert.DoesNotContain(peers.Players, p => p.PlayerId == 1);
        Assert.Equal(99, peers.Reference!.PlayerId);
        Assert.Equal([6.5, 6.5], peers.Reference.Values);
        Assert.NotNull(peers.Reference.PerformanceScore);

        var unknown = await _service.GetPeerMetricsAsync(new PeerMetricsQuery(PositionGroup.CB, "Nowhere"));
        Assert.True(unknown.HasError<ValidationError>());
        var bad = await _service.GetPeerMetricsAsync(new PeerMetricsQuery(PositionGroup.CB, "Liga", Metrics: ["nope"]));
        Assert.True(bad.HasError<ValidationError>());
    }

    [Fact]
    public async Task The_internal_call_ranks_more_than_the_limit_from_one_read_of_the_clubs_and_the_tool_call_keeps_its_limit()
    {
        Centre_backs();
        var ids = Enumerable.Range(1, 12).ToList();

        var many = await _service.GetPercentilesForManyAsync(new PercentilesQuery(ids, Metrics: [Tackles]));
        var tool = await _service.GetPercentilesAsync(new PercentilesQuery(ids, Metrics: [Tackles]));

        Assert.True(many.IsSuccess);
        Assert.Equal(12, many.Value.Players.Count);
        Assert.True(tool.IsFailed);
        await _game.Received(2).GetSquadAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_stat_with_one_value_for_every_peer_is_marked_all_equal()
    {
        _squads[1] = [.. Enumerable.Range(1, 6).Select(i => Peer(i, PitchPosition.DC, 1500, true, ("TacklesCompletedPer90", 0), ("PossessionLostPer90", i)))];

        var player = Only(await _service.GetPercentilesAsync(new PercentilesQuery([1], Metrics: [Tackles, "possessionLostPer90"])));

        Assert.True(Metric(player, Tackles).AllEqual);
        Assert.False(Metric(player, "possessionLostPer90").AllEqual);
    }

    [Fact]
    public async Task A_player_is_ranked_against_the_peers_of_his_group_with_the_minutes()
    {
        Centre_backs();
        _squads[1].Add(Peer(50, PitchPosition.ST, 1500, true, ("TacklesCompletedPer90", 20)));
        _squads[2].Add(Peer(51, PitchPosition.DC, 300, true, ("TacklesCompletedPer90", 30)));

        var player = Only(await _service.GetPercentilesAsync(new PercentilesQuery([12])));

        var tackles = Metric(player, Tackles);
        Assert.Equal(PositionGroup.CB, player.PositionGroup);
        Assert.Equal(12, player.Peers);
        Assert.Equal(12, tackles.N);
        Assert.Equal(12, tackles.Value);
        Assert.Equal(11.5 / 12 * 100, tackles.Percentile!.Value, 9);
        Assert.Equal(6.5, tackles.Median);
        Assert.Equal("tacklesCompletedPer90", tackles.Key);
        Assert.Equal("defending", tackles.Group);
    }

    [Fact]
    public async Task A_stat_where_less_is_better_is_flipped_and_marked()
    {
        Centre_backs();

        // Player 12 loses the ball least (1 per 90): the best of the group.
        var lost = Metric(Only(await _service.GetPercentilesAsync(new PercentilesQuery([12]))), "possessionLostPer90");

        Assert.True(lost.LowerIsBetter);
        Assert.Equal(11.5 / 12 * 100, lost.Percentile!.Value, 9);
        Assert.Equal(1, lost.Value);
    }

    [Fact]
    public async Task A_player_under_the_minutes_has_no_percentiles_and_says_why()
    {
        Centre_backs();
        _squads[1].Add(Peer(60, PitchPosition.DC, 450, true, ("TacklesCompletedPer90", 40)));

        var player = Only(await _service.GetPercentilesAsync(new PercentilesQuery([60])));

        Assert.Empty(player.Metrics);
        Assert.Contains("450 minutes", player.Excluded);
    }

    [Fact]
    public async Task Lowering_the_minutes_brings_the_player_in_with_the_peers_who_reach_them()
    {
        Centre_backs();
        _squads[1].Add(Peer(60, PitchPosition.DC, 450, true, ("TacklesCompletedPer90", 40)));

        var player = Only(await _service.GetPercentilesAsync(new PercentilesQuery([60], MinMinutes: 400)));

        Assert.Equal(13, player.Peers);
        Assert.Equal(12.5 / 13 * 100, Metric(player, Tackles).Percentile!.Value, 9);
    }

    [Fact]
    public async Task With_too_few_peers_there_is_a_value_and_a_median_but_no_percentile()
    {
        _squads[1] = [.. Enumerable.Range(1, 3).Select(i => Peer(i, PitchPosition.DC, 1500, true, ("TacklesCompletedPer90", i)))];

        var player = Only(await _service.GetPercentilesAsync(new PercentilesQuery([3])));

        var tackles = Metric(player, Tackles);
        Assert.Null(tackles.Percentile);
        Assert.Equal(3, tackles.N);
        Assert.Equal(2, tackles.Median);
        Assert.Contains("rough", player.Note);
    }

    [Fact]
    public async Task Peers_the_game_did_not_track_are_left_out_of_the_stat_and_not_counted_as_zeros()
    {
        Centre_backs();
        _squads[1].Add(Peer(70, PitchPosition.DC, 1500, false, ("TacklesCompletedPer90", 0), ("PressuresCompletedPer90", 0)));
        _squads[1].Add(Peer(71, PitchPosition.DC, 1500, true, ("PressuresCompletedPer90", 2)));

        var untracked = Only(await _service.GetPercentilesAsync(
            new PercentilesQuery([70], Metrics: ["pressuresCompletedPer90", "tacklesCompletedPer90"])));

        // Pressing and defending both depend on the tracking the game didn't do for him.
        Assert.Equal(["pressuresCompletedPer90", "tacklesCompletedPer90"], untracked.Unavailable);
        Assert.Empty(untracked.Metrics);
        Assert.False(untracked.Detailed ?? true);

        var tracked = Only(await _service.GetPercentilesAsync(
            new PercentilesQuery([71], Metrics: ["pressuresCompletedPer90"])));

        // Only himself has a pressure number among the peers: one value, no percentile.
        Assert.Equal(1, Metric(tracked, "pressuresCompletedPer90").N);
    }

    [Fact]
    public async Task A_group_can_be_asked_for_instead_of_the_players_own()
    {
        Centre_backs();
        _squads[1].Add(Peer(80, PitchPosition.DM, 1500, true, ("TacklesCompletedPer90", 6.5)));

        var player = Only(await _service.GetPercentilesAsync(new PercentilesQuery([80], PositionGroup: "cb")));

        Assert.Equal(PositionGroup.CB, player.PositionGroup);
        Assert.Equal([PositionGroup.DM], player.PositionGroups);
        Assert.Equal(13, player.Peers);
        Assert.Equal(6.5, Metric(player, Tackles).Median);
    }

    [Fact]
    public async Task The_groups_default_to_their_own_stats_and_composites_come_on_request()
    {
        Centre_backs();
        _squads[1].Add(Peer(
            90, PitchPosition.DC, 1500, true,
            ("TacklesCompletedPer90", 2), ("InterceptionsPer90", 1.5), ("BlocksPer90", 0.5), ("ClearancesPer90", 4), ("GoalsPer90", 0.2),
            ("ExpectedGoalsPer90", 0.1)));

        var plain = Only(await _service.GetPercentilesAsync(new PercentilesQuery([90])));
        Assert.DoesNotContain(plain.Metrics, m => m.Group == "composite");
        Assert.Contains(plain.Unavailable, key => key == "headersCompletedPer90");

        var withComposites = Only(await _service.GetPercentilesAsync(new PercentilesQuery([90], Composites: true)));

        // 2 + 1.5 + 0.5 + 4; his club's other centre-backs have no complete set, so his is the club's rate.
        Assert.Equal(8, Metric(withComposites, "defensiveActionsPer90").Value);
        Assert.Equal(1, Metric(withComposites, "relativeDefensiveActions").Value, 9);
    }

    [Fact]
    public async Task The_composites_are_worked_out_from_the_totals_and_the_teams_typical_player()
    {
        // Club 1: A does 10 defensive actions per 90 over 1000 minutes, B does 20 over 3000: the club's rate is 17.5.
        _squads[1] =
        [
            Peer(1, PitchPosition.DC, 1000, true, ("TacklesCompletedPer90", 4), ("InterceptionsPer90", 3), ("BlocksPer90", 1), ("ClearancesPer90", 2)),
            Peer(2, PitchPosition.DC, 3000, true, ("TacklesCompletedPer90", 8), ("InterceptionsPer90", 6), ("BlocksPer90", 2), ("ClearancesPer90", 4))
        ];

        var player = Only(await _service.GetPercentilesAsync(
            new PercentilesQuery([1], MinMinutes: 900, Metrics: ["relativeDefensiveActions", "defensiveActionsPer90"])));

        Assert.Equal(10.0 / 17.5, Metric(player, "relativeDefensiveActions").Value, 9);
        Assert.Equal(10, Metric(player, "defensiveActionsPer90").Value);
    }

    [Fact]
    public async Task Asking_for_the_allan_effort_score_adds_a_warning_that_it_is_a_heuristic()
    {
        _squads[1] = [Peer(1, PitchPosition.ST, 1500, true, ("GoalsPer90", 0.6))];

        var asked = await _service.GetPercentilesAsync(new PercentilesQuery([1], Metrics: ["allanEffortScore"]));
        var other = await _service.GetPercentilesAsync(new PercentilesQuery([1], Metrics: ["goalsPer90"]));

        Assert.Contains(asked.Value.Warnings, w => w.Contains("heuristic", StringComparison.Ordinal));
        Assert.DoesNotContain(other.Value.Warnings, w => w.Contains("heuristic", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Goals_minus_xg_and_effort_use_the_per_90_numbers()
    {
        _squads[1] =
        [
            Peer(
                1, PitchPosition.ST, 1500, true,
                ("GoalsPer90", 0.6), ("ExpectedGoalsPer90", 0.45), ("PressuresAttemptedPer90", 5), ("TacklesCompletedPer90", 1),
                ("InterceptionsPer90", 0.5), ("SprintsPer90", 20))
        ];

        var player = Only(await _service.GetPercentilesAsync(
            new PercentilesQuery([1], Metrics: ["goalsMinusExpectedGoalsPer90", "effortPer90"])));

        Assert.Equal(0.15, Metric(player, "goalsMinusExpectedGoalsPer90").Value, 9);
        Assert.Equal(26.5, Metric(player, "effortPer90").Value, 9);
    }

    [Fact]
    public async Task The_pool_is_kept_for_the_game_date_and_read_again_on_the_next()
    {
        Centre_backs();

        await _service.GetPercentilesAsync(new PercentilesQuery([1]));
        var second = await _service.GetPercentilesAsync(new PercentilesQuery([2]));

        Assert.True(second.Value.FromCache);
        await _game.Received(2).GetSquadAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());

        _date = new DateOnly(2026, 10, 2);
        var third = await _service.GetPercentilesAsync(new PercentilesQuery([1]));

        Assert.False(third.Value.FromCache);
        await _game.Received(4).GetSquadAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Without_a_game_date_nothing_is_kept()
    {
        Centre_backs();
        _date = null;

        await _service.GetPercentilesAsync(new PercentilesQuery([1]));
        await _service.GetPercentilesAsync(new PercentilesQuery([1]));

        await _game.Received(4).GetSquadAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Each_competition_has_its_own_pool_and_defaults_to_the_users_league()
    {
        Centre_backs();
        _squads[9] = [Peer(200, PitchPosition.DC, 1500, true, ("TacklesCompletedPer90", 3))];

        var league = await _service.GetPercentilesAsync(new PercentilesQuery([1]));
        var cup = await _service.GetPercentilesAsync(new PercentilesQuery([200], Competition: "copa"));

        Assert.Equal("Liga", league.Value.Competition);
        Assert.Equal(2, league.Value.Teams);
        Assert.Equal(12, league.Value.PlayersRead);
        Assert.Equal("Copa", cup.Value.Competition);

        // The cup keeps the clubs the league has, and its own.
        Assert.Equal(3, cup.Value.Teams);
        Assert.Equal(13, cup.Value.PlayersRead);
    }

    [Fact]
    public async Task A_player_outside_the_competition_is_reported_not_found()
    {
        Centre_backs();

        var result = await _service.GetPercentilesAsync(new PercentilesQuery([1, 999]));

        Assert.Single(result.Value.Players);
        Assert.Equal([999], result.Value.NotFound);
        Assert.Contains(result.Value.Warnings, w => w.Contains("999", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Early_in_the_season_a_warning_suggests_lowering_the_minutes()
    {
        Centre_backs(minutes: 200);

        var result = await _service.GetPercentilesAsync(new PercentilesQuery([1], MinMinutes: 900));

        Assert.Contains(result.Value.Warnings, w => w.Contains("Lower minMinutes", StringComparison.Ordinal) && w.Contains("200", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_unknown_competition_lists_the_ones_that_can_be_asked_for()
    {
        var result = await _service.GetPercentilesAsync(new PercentilesQuery([1], Competition: "Serie Z"));

        var error = Assert.IsType<ValidationError>(Assert.Single(result.Errors));
        Assert.Equal("competition", error.PropertyName);
        Assert.Contains("Liga (2 teams)", error.ErrorMessages.Single());
        Assert.Contains("Copa (3 teams)", error.ErrorMessages.Single());
        await _game.DidNotReceive().GetSquadAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("players")]
    [InlineData("minMinutes")]
    [InlineData("positionGroup")]
    [InlineData("metrics")]
    public async Task A_bad_request_is_refused_before_the_game_is_read(string parameter)
    {
        var query = parameter switch
        {
            "players" => new PercentilesQuery([]),
            "minMinutes" => new PercentilesQuery([1], MinMinutes: 6000),
            "positionGroup" => new PercentilesQuery([1], PositionGroup: "libero"),
            _ => new PercentilesQuery([1], Metrics: ["minutes", "nonsense"])
        };

        var result = await _service.GetPercentilesAsync(query);

        Assert.Equal(parameter, Assert.IsType<ValidationError>(Assert.Single(result.Errors)).PropertyName);
        await _game.DidNotReceive().GetCompetitionTeamsAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_game_that_cannot_be_read_is_reported_as_unavailable()
    {
        _game.GetCompetitionTeamsAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new GameUnavailableException("closed"));

        var result = await _service.GetPercentilesAsync(new PercentilesQuery([1]));

        Assert.IsType<GameUnavailableError>(Assert.Single(result.Errors));
    }

    [Fact]
    public async Task A_real_left_back_read_by_the_mapper_is_ranked_among_full_backs()
    {
        // Dorian Mela of the FM27 fixture: 2098 minutes, 31 tackles, 362 possessions lost.
        var config = new TypeAdapterConfig();
        new MappingConfig().Register(config);
        var dto = JsonSerializer.Deserialize<BridgePlayerDto>(PlayerStatGroupsTests.LeftBack)!;
        var lanza = dto.BuildAdapter(config)
            .AddParameters(MappingConfig.StatGroupsParameter, (IReadOnlyCollection<PlayerStatGroup>)Enum.GetValues<PlayerStatGroup>())
            .AdaptToType<Player>();
        lanza.Id = 5;
        lanza.PositionCodes = [PitchPosition.DL, PitchPosition.WBL];

        _squads[1] =
        [
            lanza,
            .. Enumerable.Range(1, 8).Select(i => Peer(100 + i, PitchPosition.DR, 1800, true, ("TacklesCompletedPer90", i * 0.25), ("PossessionLostPer90", 20 - i)))
        ];

        var player = Only(await _service.GetPercentilesAsync(new PercentilesQuery([5])));

        var tackles = Metric(player, Tackles);
        Assert.Equal(PositionGroup.FB, player.PositionGroup);
        Assert.Equal(2098, player.Minutes);
        Assert.Equal(31.0 / 2098 * 90, tackles.Value, 9);
        Assert.Equal(9, tackles.N);
        Assert.Equal(362.0 / 2098 * 90, Metric(player, "possessionLostPer90").Value, 9);
    }

    private static Player WithCodes(Player player, params PitchPosition[] codes)
    {
        player.PositionCodes = [.. codes];
        return player;
    }

    [Theory]
    [InlineData(PositionGroup.CB, PitchPosition.DR, PitchPosition.DC)]
    [InlineData(PositionGroup.CB, PitchPosition.DC, PitchPosition.DR, PitchPosition.DL)]
    [InlineData(PositionGroup.AM, PitchPosition.AMR, PitchPosition.AML, PitchPosition.AMC)]
    [InlineData(PositionGroup.DM, PitchPosition.DM, PitchPosition.MC)]
    [InlineData(PositionGroup.CM, PitchPosition.MC, PitchPosition.MR, PitchPosition.ML)]
    [InlineData(PositionGroup.FB, PitchPosition.DR, PitchPosition.WBR)]
    [InlineData(PositionGroup.W, PitchPosition.MR, PitchPosition.AMR)]
    [InlineData(PositionGroup.ST, PitchPosition.AMR, PitchPosition.ST)]
    [InlineData(PositionGroup.GK, PitchPosition.GK)]
    public void A_players_default_group_prefers_the_central_job_whatever_the_order_of_his_positions(
        PositionGroup expected, params PitchPosition[] codes)
    {
        Assert.Equal(expected, PositionGroups.Default(new Player { Name = "x", PositionCodes = [.. codes] }));
    }

    [Fact]
    public void A_player_with_no_positions_has_no_default_group()
    {
        Assert.Null(PositionGroups.Default(new Player { Name = "x" }));
    }

    [Fact]
    public async Task Peers_are_everyone_who_can_play_the_group_not_just_those_listed_for_it_first()
    {
        Centre_backs();

        // A "D (RC)": ranked as a CB, and a peer of the full-backs too.
        _squads[1].Add(WithCodes(Peer(40, PitchPosition.DR, 1500, true, ("TacklesCompletedPer90", 6.5)), PitchPosition.DR, PitchPosition.DC));
        _squads[2].Add(Peer(41, PitchPosition.DR, 1500, true, ("TacklesCompletedPer90", 3)));

        var centreBack = Only(await _service.GetPercentilesAsync(new PercentilesQuery([40])));
        Assert.Equal(PositionGroup.CB, centreBack.PositionGroup);
        Assert.Equal([PositionGroup.FB, PositionGroup.CB], centreBack.PositionGroups);
        Assert.Equal(13, centreBack.Peers);

        var fullBack = Only(await _service.GetPercentilesAsync(new PercentilesQuery([41])));
        Assert.Equal(PositionGroup.FB, fullBack.PositionGroup);
        Assert.Equal(2, fullBack.Peers);
    }

    [Fact]
    public async Task A_players_listed_twice_across_squads_counts_once()
    {
        Centre_backs();
        _squads[2].Add(Peer(1, PitchPosition.DC, 1500, true, ("TacklesCompletedPer90", 1)));

        var result = await _service.GetPercentilesAsync(new PercentilesQuery([1]));

        Assert.Equal(12, result.Value.PlayersRead);
    }

    [Fact]
    public async Task A_goalkeeper_is_ranked_on_what_he_prevents_and_not_on_what_the_defence_in_front_allows()
    {
        _squads[1] = [.. Enumerable.Range(1, 6).Select(i => Peer(
            i, PitchPosition.GK, 1500, true, ("ExpectedGoalsPreventedPer90", i * 0.1), ("SavePercentage", 60 + i), ("ExpectedSavePercentage", 70),
            ("ConcededPer90", 2 - i * 0.1), ("SavesPer90", 3)))];

        var plain = Only(await _service.GetPercentilesAsync(new PercentilesQuery([6])));

        Assert.Equal(["expectedGoalsPreventedPer90", "savePercentage", "expectedSavePercentage"], plain.Metrics.Select(m => m.Key));

        var asked = Only(await _service.GetPercentilesAsync(new PercentilesQuery([6], Metrics: ["concededPer90"])));

        // Conceding least is the best: flipped.
        Assert.True(Metric(asked, "concededPer90").LowerIsBetter);
        Assert.Equal(5.5 / 6 * 100, Metric(asked, "concededPer90").Percentile!.Value, 9);
    }

    [Fact]
    public async Task Goal_mistakes_are_ranked_per_90_and_flipped_and_season_totals_are_refused()
    {
        Centre_backs();
        _squads[1].Add(Peer(30, PitchPosition.DC, 1500, true, ("GoalMistakesPer90", 0)));

        var player = Only(await _service.GetPercentilesAsync(new PercentilesQuery([30], Metrics: ["goalMistakesPer90"])));
        Assert.True(Metric(player, "goalMistakesPer90").LowerIsBetter);

        foreach (var total in new[] { "goalMistakes", "saves", "cleanSheets", "keyHeaders", "expectedGoalsPrevented", "savesHeld", "minutes" })
        {
            var refused = await _service.GetPercentilesAsync(new PercentilesQuery([1], Metrics: [total]));
            var error = Assert.IsType<ValidationError>(Assert.Single(refused.Errors));
            Assert.Equal("metrics", error.PropertyName);
            Assert.Contains("total", error.ErrorMessages.Single(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_stat_with_few_values_is_marked_rough()
    {
        _squads[1] = [.. Enumerable.Range(1, 6).Select(i => Peer(i, PitchPosition.DC, 1500, true, ("TacklesCompletedPer90", i)))];

        var player = Only(await _service.GetPercentilesAsync(new PercentilesQuery([6], Metrics: [Tackles])));

        Assert.True(Metric(player, Tackles).Rough);
    }

    [Fact]
    public async Task The_early_season_warning_looks_at_the_minutes_there_are_not_at_the_share_of_players()
    {
        Centre_backs(minutes: 1500);

        // The most anyone has played is 1500: a cut over half of it (750) warns, one at or under it doesn't.
        Assert.Empty((await _service.GetPercentilesAsync(new PercentilesQuery([1], MinMinutes: 750))).Value.Warnings);
        Assert.NotEmpty((await _service.GetPercentilesAsync(new PercentilesQuery([1], MinMinutes: 751))).Value.Warnings);
    }

    [Fact]
    public async Task A_club_the_game_fails_on_is_left_out_with_a_warning_and_read_again_next_time()
    {
        Centre_backs();
        var failing = true;
        _game.GetSquadAsync(2, Arg.Any<CancellationToken>()).Returns(_ => failing
            ? throw new GameUnavailableException("busy")
            : _squads[2]);

        var first = await _service.GetPercentilesAsync(new PercentilesQuery([1]));

        Assert.Equal(6, first.Value.PlayersRead);
        Assert.Contains(first.Value.Warnings, w => w.Contains("1 of 2 clubs read", StringComparison.Ordinal) && w.Contains("Beta", StringComparison.Ordinal));

        failing = false;
        _game.ClearReceivedCalls();
        var second = await _service.GetPercentilesAsync(new PercentilesQuery([1]));

        // Only the club that failed is read again; the first club's squad was kept.
        Assert.Equal(12, second.Value.PlayersRead);
        await _game.Received(1).GetSquadAsync(2, Arg.Any<CancellationToken>());
        await _game.DidNotReceive().GetSquadAsync(1, Arg.Any<CancellationToken>());
        Assert.False(second.Value.FromCache);
        Assert.DoesNotContain(second.Value.Warnings, w => w.Contains("clubs read", StringComparison.Ordinal));
    }

    [Fact]
    public async Task When_no_club_can_be_read_the_game_is_unavailable()
    {
        _game.GetSquadAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns<List<Player>>(_ => throw new GameUnavailableException("closed"));

        var result = await _service.GetPercentilesAsync(new PercentilesQuery([1]));

        Assert.IsType<GameUnavailableError>(Assert.Single(result.Errors));
    }

    [Fact]
    public async Task Refresh_reads_every_club_again_on_the_same_date()
    {
        Centre_backs();

        await _service.GetPercentilesAsync(new PercentilesQuery([1]));
        var again = await _service.GetPercentilesAsync(new PercentilesQuery([1], Refresh: true));

        Assert.False(again.Value.FromCache);
        await _game.Received(4).GetSquadAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_competition_with_more_clubs_than_can_be_read_is_refused_by_its_real_size()
    {
        _game.GetCompetitionTeamsAsync(Arg.Any<CancellationToken>()).Returns(
        [
            new CompetitionTeams("Mundial", [.. Enumerable.Range(1, PercentilesService.MaxTeams + 1).Select(i => new KnownTeam(i, $"T{i}", "Mundial"))])
        ]);

        var result = await _service.GetPercentilesAsync(new PercentilesQuery([1]));

        Assert.Equal("competition", Assert.IsType<ValidationError>(Assert.Single(result.Errors)).PropertyName);
        await _game.DidNotReceive().GetSquadAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    // A league the user doesn't play in: clubs 50 and 51, six centre-backs each, tackles per 90 from 101 up.
    private void Foreign_league(int minutes = 1500)
    {
        for (var i = 1; i <= 12; i++)
        {
            var team = i <= 6 ? 50 : 51;
            _squads.TryAdd(team, []);
            _squads[team].Add(Peer(200 + i, PitchPosition.DC, minutes, true, ("TacklesCompletedPer90", 100 + i)));
        }

        _leagues.GetLeagueOfPlayerAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(call => call.Arg<int>() > 200
            ? new CompetitionTeams("Liga Vizinha", [new KnownTeam(50, "Delta", "Liga Vizinha"), new KnownTeam(51, "Eco", "Liga Vizinha")], 500)
            : null);
    }

    [Fact]
    public async Task A_player_of_another_league_is_ranked_against_his_own_league_and_the_pool_is_named()
    {
        Foreign_league();

        var result = await _service.GetPercentilesAsync(new PercentilesQuery([212], Metrics: [Tackles]));

        var player = Only(result);
        Assert.Empty(result.Value.NotFound);
        Assert.Equal("Liga Vizinha", player.Competition);
        Assert.Equal("Liga Vizinha", result.Value.Competition);
        Assert.Equal(12, Metric(player, Tackles).N);
        Assert.Equal(11.5 / 12 * 100, Metric(player, Tackles).Percentile!.Value, 9);
        var pool = Assert.Single(result.Value.Pools);
        Assert.Equal(("Liga Vizinha", 2, 2, 12), (pool.Competition, pool.Teams, pool.ClubsRead, pool.PlayersRead));
        // The user's league isn't read when nobody is in it.
        await _game.DidNotReceive().GetSquadAsync(1, Arg.Any<CancellationToken>());
        Assert.DoesNotContain(result.Value.Warnings, w => w.Contains("different leagues"));
    }

    [Fact]
    public async Task Players_of_two_leagues_are_each_ranked_in_their_own_with_a_warning_that_they_are_not_comparable()
    {
        Centre_backs();
        Foreign_league();
        _leagues.GetLeagueOfPlayerAsync(Arg.Is<int>(id => id <= 12), Arg.Any<CancellationToken>())
            .Returns(new CompetitionTeams("liga", [new KnownTeam(1, "Alfa", "Liga")]));

        var result = await _service.GetPercentilesAsync(new PercentilesQuery([12, 212], Metrics: [Tackles]));

        Assert.True(result.IsSuccess);
        Assert.Equal(["Liga", "Liga Vizinha"], result.Value.Players.Select(p => p.Competition));
        Assert.Equal(["Liga", "Liga Vizinha"], result.Value.Pools.Select(p => p.Competition));
        Assert.Contains(result.Value.Warnings, w => w.Contains("different leagues") && w.Contains("aren't comparable"));
        Assert.Equal(11.5 / 12 * 100, Metric(result.Value.Players[0], Tackles).Percentile!.Value, 9);
    }

    [Fact]
    public async Task A_player_whose_league_cant_be_found_is_looked_for_in_the_users_league_as_before()
    {
        Centre_backs();

        var result = await _service.GetPercentilesAsync(new PercentilesQuery([12, 999], Metrics: [Tackles]));

        Assert.Equal([999], result.Value.NotFound);
        Assert.Equal("Liga", Assert.Single(result.Value.Players).Competition);
        Assert.Contains(result.Value.Warnings, w => w.Contains("Not ranked") && w.Contains("999"));
    }

    [Fact]
    public async Task A_league_with_too_many_teams_is_not_read_and_the_player_is_not_ranked()
    {
        Centre_backs();
        _leagues.GetLeagueOfPlayerAsync(500, Arg.Any<CancellationToken>()).Returns(
            new CompetitionTeams("Gigante", [.. Enumerable.Range(100, PercentilesService.MaxTeams + 1).Select(i => new KnownTeam(i, $"T{i}", "Gigante"))]));

        var result = await _service.GetPercentilesAsync(new PercentilesQuery([500, 12], Metrics: [Tackles]));

        Assert.Equal([500], result.Value.NotFound);
        Assert.Contains(result.Value.Warnings, w => w.Contains("Gigante has 41 teams"));
        Assert.Equal(12, Assert.Single(result.Value.Players).PlayerId);
    }

    // Live 2026-12-07 (Almazbekov): the game answered 400 "'ScoutingCentreActions.Players' is empty: nothing has UniqueId '2000100275'",
    // and with no other player the whole call failed as an invalid `competition`.
    [Fact]
    public async Task A_player_gone_from_the_recommendations_is_not_found_with_his_own_warning_and_the_call_succeeds()
    {
        _leagues.GetLeagueOfPlayerAsync(2000100275, Arg.Any<CancellationToken>()).Returns<Task<CompetitionTeams?>>(_ =>
            throw new PlayerNotLocatedException("he is no longer in the recommendations: the game's list changed since it listed him."));

        var result = await _service.GetPercentilesAsync(new PercentilesQuery([2000100275], Metrics: [Tackles]));

        Assert.True(result.IsSuccess);
        Assert.Equal([2000100275], result.Value.NotFound);
        Assert.Empty(result.Value.Players);
        Assert.Contains(result.Value.Warnings, w => w.Contains("Player 2000100275 isn't ranked: he is no longer in the recommendations"));
        Assert.DoesNotContain(result.Value.Warnings, w => w.Contains("Not ranked:"));
    }

    [Fact]
    public async Task A_raw_400_from_the_game_for_one_player_is_not_an_invalid_competition()
    {
        _leagues.GetLeagueOfPlayerAsync(2000100275, Arg.Any<CancellationToken>()).Returns<Task<CompetitionTeams?>>(_ =>
            throw new GameItemNotFoundException(
                "The game doesn't have what was asked for at ScoutingCentreActions.Players[UniqueId=2000100275]: 'ScoutingCentreActions.Players' is empty: nothing has UniqueId '2000100275'.",
                "ScoutingCentreActions.Players[UniqueId=2000100275]"));

        var result = await _service.GetPercentilesAsync(new PercentilesQuery([2000100275], Metrics: [Tackles]));

        Assert.True(result.IsSuccess);
        Assert.Equal([2000100275], result.Value.NotFound);
        Assert.Contains(result.Value.Warnings, w => w.Contains("Player 2000100275 isn't ranked") && w.Contains("nothing has UniqueId"));
    }

    // A busy game is told as busy, not as a player that couldn't be found.
    [Fact]
    public async Task A_busy_game_while_looking_for_the_only_player_is_game_unavailable_not_a_not_found_report()
    {
        _leagues.GetLeagueOfPlayerAsync(2000100207, Arg.Any<CancellationToken>()).Returns<Task<CompetitionTeams?>>(_ =>
            throw new GameUnavailableException("The game is busy (Processing): ask again when it is idle (the Continue button back to CanContinue)."));

        var result = await _service.GetPercentilesAsync(new PercentilesQuery([2000100207], Metrics: [Tackles]));

        Assert.True(result.IsFailed);
        var error = Assert.IsType<GameUnavailableError>(Assert.Single(result.Errors));
        Assert.Contains("busy (Processing)", error.Message);
    }

    // A query the game refused while looking for the only player stays that (422), not a game that didn't answer (503).
    [Fact]
    public async Task A_refused_query_while_looking_for_the_only_player_is_a_query_not_understood_not_game_unavailable()
    {
        _leagues.GetLeagueOfPlayerAsync(2000100207, Arg.Any<CancellationToken>()).Returns<Task<CompetitionTeams?>>(_ =>
            throw new GameQueryNotUnderstoodException(
                "The game didn't understand the query at Person.Club.MainTeam.Division.TeamList: unknown property 'TeamList'.",
                "Person.Club.MainTeam.Division.TeamList"));

        var result = await _service.GetPercentilesAsync(new PercentilesQuery([2000100207], Metrics: [Tackles]));

        Assert.True(result.IsFailed);
        var error = Assert.IsType<GameQueryNotUnderstoodError>(Assert.Single(result.Errors));
        Assert.Contains("unknown property 'TeamList'", error.Message);
    }

    // A game that didn't answer for one player outweighs a query it refused for another: asking again may help.
    [Fact]
    public async Task A_busy_game_and_a_refused_query_with_nobody_ranked_is_game_unavailable()
    {
        _leagues.GetLeagueOfPlayerAsync(2000100207, Arg.Any<CancellationToken>()).Returns<Task<CompetitionTeams?>>(_ =>
            throw new GameQueryNotUnderstoodException("The game didn't understand the query.", "Person.Club.MainTeam.Division.TeamList"));
        _leagues.GetLeagueOfPlayerAsync(2000100208, Arg.Any<CancellationToken>()).Returns<Task<CompetitionTeams?>>(_ =>
            throw new GameUnavailableException("The game is busy (Processing): ask again when it is idle (the Continue button back to CanContinue)."));

        var result = await _service.GetPercentilesAsync(new PercentilesQuery([2000100207, 2000100208], Metrics: [Tackles]));

        Assert.True(result.IsFailed);
        var error = Assert.IsType<GameUnavailableError>(Assert.Single(result.Errors));
        Assert.Contains("busy (Processing)", error.Message);
    }

    [Fact]
    public async Task A_player_whose_club_has_no_division_is_not_found_with_that_reason()
    {
        _leagues.GetLeagueOfPlayerAsync(2000100207, Arg.Any<CancellationToken>()).Returns<Task<CompetitionTeams?>>(_ =>
            throw new PlayerNotLocatedException("he has no club, or his club has no division, so he has no league to be ranked against."));

        var result = await _service.GetPercentilesAsync(new PercentilesQuery([2000100207], Metrics: [Tackles]));

        Assert.True(result.IsSuccess);
        Assert.Equal([2000100207], result.Value.NotFound);
        Assert.Contains(result.Value.Warnings, w => w.Contains("no division"));
    }

    [Fact]
    public async Task An_explicit_competition_and_the_internal_call_never_look_for_a_players_league()
    {
        Centre_backs();

        await _service.GetPercentilesAsync(new PercentilesQuery([12], "Liga"));
        await _service.GetPercentilesForManyAsync(new PercentilesQuery([12]));

        await _leagues.DidNotReceive().GetLeagueOfPlayerAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_league_pool_is_kept_per_club_for_the_date_so_a_second_player_of_it_reads_nothing()
    {
        Foreign_league();

        await _service.GetPercentilesAsync(new PercentilesQuery([212]));
        var again = await _service.GetPercentilesAsync(new PercentilesQuery([205]));

        Assert.True(again.Value.FromCache);
        Assert.True(Assert.Single(again.Value.Pools).FromCache);
        await _game.Received(2).GetSquadAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    private static CompetitionTeams Foreign(int id, string name, params int[] clubs)
    {
        return new CompetitionTeams(name, [.. clubs.Select(c => new KnownTeam(c, $"C{c}", name))], id);
    }

    [Fact]
    public async Task Two_leagues_with_the_same_name_but_different_ids_are_two_pools()
    {
        _squads[50] = [.. Enumerable.Range(1, 6).Select(i => Peer(300 + i, PitchPosition.DC, 1500, true, ("TacklesCompletedPer90", i)))];
        _squads[60] = [.. Enumerable.Range(1, 6).Select(i => Peer(400 + i, PitchPosition.DC, 1500, true, ("TacklesCompletedPer90", i)))];
        _leagues.GetLeagueOfPlayerAsync(301, Arg.Any<CancellationToken>()).Returns(Foreign(1, "Premier", 50));
        _leagues.GetLeagueOfPlayerAsync(401, Arg.Any<CancellationToken>()).Returns(Foreign(2, "Premier", 60));

        var result = await _service.GetPercentilesAsync(new PercentilesQuery([301, 401], Metrics: [Tackles]));

        Assert.Equal(2, result.Value.Pools.Count);
        Assert.Empty(result.Value.NotFound);
        Assert.Contains(result.Value.Warnings, w => w.Contains("different leagues"));
    }

    [Fact]
    public async Task A_league_lookup_that_fails_leaves_the_player_not_found_and_keeps_the_other_leagues()
    {
        _squads[50] = [.. Enumerable.Range(1, 6).Select(i => Peer(300 + i, PitchPosition.DC, 1500, true, ("TacklesCompletedPer90", i)))];
        _leagues.GetLeagueOfPlayerAsync(301, Arg.Any<CancellationToken>()).Returns(Foreign(1, "Premier", 50));
        _leagues.GetLeagueOfPlayerAsync(999, Arg.Any<CancellationToken>()).Returns<Task<CompetitionTeams?>>(_ => throw new GameUnavailableException("busy"));

        var result = await _service.GetPercentilesAsync(new PercentilesQuery([301, 999], Metrics: [Tackles]));

        Assert.True(result.IsSuccess);
        Assert.Single(result.Value.Players);
        Assert.Equal([999], result.Value.NotFound);
        Assert.Contains(result.Value.Warnings, w => w.Contains("busy"));
    }

    [Fact]
    public async Task The_users_league_is_recognised_by_its_clubs_even_when_the_game_spells_its_name_differently()
    {
        Centre_backs();
        _leagues.GetLeagueOfPlayerAsync(12, Arg.Any<CancellationToken>()).Returns(Foreign(77, "Líga (Short)", 1, 2));

        var result = await _service.GetPercentilesAsync(new PercentilesQuery([12, 5], Metrics: [Tackles]));

        var pool = Assert.Single(result.Value.Pools);
        Assert.Equal("Liga", pool.Competition);
        Assert.Equal(2, result.Value.Players.Count);
    }

    [Fact]
    public async Task No_more_than_three_leagues_are_read_in_a_call_and_the_rest_are_warned_about()
    {
        for (var n = 1; n <= 4; n++)
        {
            _squads[70 + n] = [.. Enumerable.Range(1, 6).Select(i => Peer(n * 1000 + i, PitchPosition.DC, 1500, true, ("TacklesCompletedPer90", i)))];
            _leagues.GetLeagueOfPlayerAsync(n * 1000 + 1, Arg.Any<CancellationToken>()).Returns(Foreign(n, $"L{n}", 70 + n));
        }

        var result = await _service.GetPercentilesAsync(new PercentilesQuery([1001, 2001, 3001, 4001], Metrics: [Tackles]));

        Assert.Equal(PercentilesService.MaxLeagues, result.Value.Pools.Count);
        Assert.Equal([4001], result.Value.NotFound);
        Assert.Contains(result.Value.Warnings, w => w.Contains("league limit") && w.Contains("4001"));
    }

    [Fact]
    public async Task A_foreign_league_the_game_cant_answer_for_is_warned_about_without_failing_the_call()
    {
        Centre_backs();
        _squads[50] = [Peer(301, PitchPosition.DC, 1500)];
        _game.GetSquadAsync(50, Arg.Any<CancellationToken>()).Returns<Task<List<Player>>>(_ => throw new GameUnavailableException("busy"));
        _leagues.GetLeagueOfPlayerAsync(301, Arg.Any<CancellationToken>()).Returns(Foreign(1, "Premier", 50));

        var result = await _service.GetPercentilesAsync(new PercentilesQuery([12, 301], Metrics: [Tackles]));

        Assert.True(result.IsSuccess);
        Assert.Equal([301], result.Value.NotFound);
        Assert.Equal(12, Assert.Single(result.Value.Players).PlayerId);
        Assert.Contains(result.Value.Warnings, w => w.Contains("Premier") && w.Contains("not ranked"));
    }

    [Fact]
    public async Task A_club_that_failed_is_not_kept_so_the_next_call_reads_it_again()
    {
        _squads[50] = [.. Enumerable.Range(1, 6).Select(i => Peer(300 + i, PitchPosition.DC, 1500))];
        _leagues.GetLeagueOfPlayerAsync(301, Arg.Any<CancellationToken>()).Returns(Foreign(1, "Premier", 50, 51));
        var failing = true;
        _game.GetSquadAsync(51, Arg.Any<CancellationToken>()).Returns<Task<List<Player>>>(_ => failing ? throw new GameUnavailableException("moved") : Task.FromResult(new List<Player>()));

        await _service.GetPercentilesAsync(new PercentilesQuery([301]));
        failing = false;
        await _service.GetPercentilesAsync(new PercentilesQuery([301]));

        await _game.Received(2).GetSquadAsync(51, Arg.Any<CancellationToken>());
        await _game.Received(1).GetSquadAsync(50, Arg.Any<CancellationToken>());
    }
}
