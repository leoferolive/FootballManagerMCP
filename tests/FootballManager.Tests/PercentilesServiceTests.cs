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
    private readonly PeerPoolCache _cache = new();
    private readonly PercentilesService _service;
    private readonly Dictionary<int, List<Player>> _squads = [];
    private DateOnly? _date = new(2026, 10, 1);

    public PercentilesServiceTests()
    {
        _service = new PercentilesService(_game, _cache);
        _game.GetTeamsAsync(Arg.Any<CancellationToken>()).Returns(
        [
            new KnownTeam(1, "Alfa", "Liga"),
            new KnownTeam(2, "Beta", "Liga"),
            new KnownTeam(9, "Gama", "Copa")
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
        Assert.Equal(1, cup.Value.PlayersRead);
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

        Assert.Contains(result.Value.Warnings, w => w.Contains("Lower minMinutes", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_unknown_competition_lists_the_ones_that_can_be_asked_for()
    {
        var result = await _service.GetPercentilesAsync(new PercentilesQuery([1], Competition: "Serie Z"));

        var error = Assert.IsType<ValidationError>(Assert.Single(result.Errors));
        Assert.Equal("competition", error.PropertyName);
        Assert.Contains("Liga (2 teams)", error.ErrorMessages.Single());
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
        await _game.DidNotReceive().GetTeamsAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_game_that_cannot_be_read_is_reported_as_unavailable()
    {
        _game.GetTeamsAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new GameUnavailableException("closed"));

        var result = await _service.GetPercentilesAsync(new PercentilesQuery([1]));

        Assert.IsType<GameUnavailableError>(Assert.Single(result.Errors));
    }

    [Fact]
    public async Task A_real_left_back_read_by_the_mapper_is_ranked_among_full_backs()
    {
        // Patryck Lanza of the FM27 fixture: 2098 minutes, 31 tackles, 362 possessions lost.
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
}
