using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Application.Services;
using FootballManager.Domain.Players;
using FootballManager.Domain.Scouting;
using FootballManager.Infrastructure.Clients;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos.Scouting;
using FootballManager.Infrastructure.Mappings;
using Mapster;
using McpServer.Tools;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FootballManager.Tests;

// The season's numbers on the players of the scouting lists: read through the machinery of the squad's stat groups (the
// same fixtures, the plugin's own answers for three players of an FM27 27.1.1 save), cut by minutes and ranked by a stat.
public class ScoutedPlayerStatsTests
{
    private static readonly PlayerStatGroup[] Pressing = [PlayerStatGroup.Pressing];

    private readonly TypeAdapterConfig _config = new();

    // The client adapts with the global config, as the app registers it at start.
    static ScoutedPlayerStatsTests()
    {
        Infrastructure.Mappings.MapsterSetup.Ensure();
    }

    public ScoutedPlayerStatsTests()
    {
        new MappingConfig().Register(_config);
        new Api.Mappings.MappingConfig().Register(_config);
    }

    // A scouted player as the plugin answers for a list: his stat paths come back with the scouting ones.
    private static BridgeScoutedPlayerDto Scouted(string stats, int id, string? name = null)
    {
        var node = JsonNode.Parse(stats)!.AsObject();
        node[GameConstants.UniqueId] = id;
        node[GameConstants.Name] = name ?? $"Player {id}";
        return JsonSerializer.Deserialize<BridgeScoutedPlayerDto>(node.ToJsonString())!;
    }

    private ScoutedPlayer Adapt(BridgeScoutedPlayerDto player, PlayerStatGroup[]? groups, bool usage = true)
    {
        return player.BuildAdapter(_config)
            .AddParameters(MappingConfig.StatGroupsParameter, (IReadOnlyCollection<PlayerStatGroup>)(groups ?? []))
            .AddParameters(MappingConfig.StatUsageParameter, usage)
            .AdaptToType<ScoutedPlayer>();
    }

    [Fact]
    public void A_scouted_player_reads_his_groups_like_a_squad_player_does()
    {
        var squad = JsonSerializer.Deserialize<FootballManager.Infrastructure.Dtos.Players.BridgePlayerDto>(PlayerStatGroupsTests.LeftBack)!
            .BuildAdapter(_config)
            .AddParameters(MappingConfig.StatGroupsParameter, (IReadOnlyCollection<PlayerStatGroup>)Pressing)
            .AdaptToType<Player>().StatGroups!;

        var scouted = Adapt(Scouted(PlayerStatGroupsTests.LeftBack, 7), Pressing).StatGroups!;

        Assert.Equal(2098, scouted.Usage.Minutes);
        Assert.Equal(squad.Usage.DistanceKmPer90, scouted.Usage.DistanceKmPer90);
        Assert.Equal(squad.Groups[PlayerStatGroup.Pressing], scouted.Groups[PlayerStatGroup.Pressing]);
        Assert.Equal(181.0 / 2098 * 90, scouted.Groups[PlayerStatGroup.Pressing]["PressuresAttemptedPer90"], 9);
        Assert.Single(scouted.Groups);
    }

    [Fact]
    public void With_no_group_but_usage_a_player_has_his_minutes_alone()
    {
        var detail = Adapt(Scouted(PlayerStatGroupsTests.LeftBack, 7), null).StatGroups!;

        Assert.Equal(2098, detail.Usage.Minutes);
        Assert.True(detail.Usage.Detailed);
        Assert.Empty(detail.Groups);
    }

    [Fact]
    public void Without_any_stat_request_a_scouted_player_has_no_stat_block()
    {
        Assert.Null(Adapt(Scouted(PlayerStatGroupsTests.LeftBack, 7), null, usage: false).StatGroups);
    }

    [Fact]
    public void Under_ninety_minutes_only_the_usage_comes_and_no_minutes_means_no_block()
    {
        var reserve = Adapt(Scouted(PlayerStatGroupsTests.Reserve, 8), Pressing).StatGroups!;
        Assert.Equal(60, reserve.Usage.Minutes);
        Assert.Empty(reserve.Groups);

        var none = JsonNode.Parse(PlayerStatGroupsTests.Reserve)!.AsObject();
        none.Remove("Minutes");
        Assert.Null(Adapt(Scouted(none.ToJsonString(), 9), Pressing).StatGroups);
    }

    [Fact]
    public void A_player_the_game_did_not_track_has_no_tracking_groups_and_a_goalkeeper_keeps_his_real_zero()
    {
        var untracked = JsonNode.Parse(PlayerStatGroupsTests.LeftBack)!.AsObject();
        untracked["DistanceRan"] = 0;
        untracked["PossessionLost"] = 0;
        var detail = Adapt(Scouted(untracked.ToJsonString(), 1), [PlayerStatGroup.Pressing, PlayerStatGroup.Shooting]).StatGroups!;

        Assert.False(detail.Usage.Detailed);
        Assert.DoesNotContain(PlayerStatGroup.Pressing, detail.Groups.Keys);
        Assert.Contains(PlayerStatGroup.Shooting, detail.Groups.Keys);

        var goalkeeper = Adapt(Scouted(PlayerStatGroupsTests.Goalkeeper, 2), Pressing).StatGroups!;
        Assert.Equal(0, goalkeeper.Groups[PlayerStatGroup.Pressing]["PressuresAttemptedPer90"]);
    }

    [Fact]
    public void The_stats_are_the_same_whether_a_player_is_hidden_from_the_scouts_or_not()
    {
        // Stats aren't masked by scouting: a player at knowledge level 0 has them as any other.
        var player = Scouted(PlayerStatGroupsTests.LeftBack, 3);
        player.Knowledge = new BridgeKnowledgeDto { ActualValue = 0, MaxValue = 5 };

        Assert.Equal(2098, Adapt(player, Pressing).StatGroups!.Usage.Minutes);
    }

    [Fact]
    public void The_api_names_a_scouted_players_groups_like_a_squad_players()
    {
        var response = Adapt(Scouted(PlayerStatGroupsTests.LeftBack, 7), Pressing).Adapt<FootballManager.Api.Responses.Scouting.ScoutedPlayerResponse>(_config);

        Assert.Equal(["usage", "pressing"], response.StatGroups!.Keys);
        var pressing = Assert.IsType<Dictionary<string, double>>(response.StatGroups["pressing"]);
        Assert.Equal(Math.Round(181.0 / 2098 * 90, 3), pressing["pressuresAttemptedPer90"]);
    }

    [Theory]
    [InlineData("pressing.pressuresAttemptedPer90", PlayerStatGroup.Pressing, "PressuresAttemptedPer90")]
    [InlineData("Pressing.PressuresAttemptedPer90", PlayerStatGroup.Pressing, "PressuresAttemptedPer90")]
    [InlineData("progressivePassesPer90", PlayerStatGroup.Passing, "ProgressivePassesPer90")]
    [InlineData("pressureSuccessPercentage", PlayerStatGroup.Pressing, "PressureSuccessPercentage")]
    [InlineData("shooting.nonPenaltyExpectedGoalsPlusExpectedAssistsPer90", PlayerStatGroup.Shooting, "NonPenaltyExpectedGoalsPlusExpectedAssistsPer90")]
    public void A_sort_key_names_a_stat_with_or_without_its_group(string key, PlayerStatGroup group, string name)
    {
        Assert.Equal(new PlayerStatKey(group, name), PlayerStatKeys.Resolve(key));
    }

    [Theory]
    [InlineData("minutes", "Minutes")]
    [InlineData("usage.distanceKmPer90", "DistanceKmPer90")]
    [InlineData("appearances", "Appearances")]
    public void A_sort_key_can_name_a_usage_number(string key, string name)
    {
        Assert.Equal(new PlayerStatKey(null, name), PlayerStatKeys.Resolve(key));
    }

    [Fact]
    public void A_key_is_trimmed_around_both_its_parts()
    {
        Assert.Equal(new PlayerStatKey(PlayerStatGroup.Pressing, "PressuresAttemptedPer90"), PlayerStatKeys.Resolve(" pressing . pressuresAttemptedPer90 "));
    }

    [Theory]
    [InlineData("")]
    [InlineData("pressing.progressivePassesPer90")]
    [InlineData("tacklesWonPer90")]
    [InlineData("usage.detailed")]
    [InlineData("2")]
    [InlineData("pressing.")]
    public void Anything_else_names_no_stat(string key)
    {
        Assert.Null(PlayerStatKeys.Resolve(key));
    }

    [Fact]
    public void The_paths_for_usage_alone_are_the_minutes_and_the_tracking_check()
    {
        Assert.Empty(PlayerStatConstants.PathsFor([]));
        Assert.Equal(
            ["Appearances", "Minutes", "DistanceRan", "PossessionLost", "StartingAppearances", "SubAppearances", "ManOfMatch", "OverallAverageRating", "Height"],
            PlayerStatConstants.PathsFor([], withUsage: true));
    }

    // --- The service: cut by minutes, ranked by a stat -------------------------------------------------------------

    private readonly IScoutingGameClient _game = Substitute.For<IScoutingGameClient>();
    private readonly IPlayerSearchGameClient _search = Substitute.For<IPlayerSearchGameClient>();

    private ScoutingService Service()
    {
        _game.GetFocusesAsync(Arg.Any<CancellationToken>()).Returns([]);
        return new ScoutingService(_game, _search);
    }

    private static ScoutedPlayer Player(string name, int? minutes, double? pressures = null, int grade = 5, int? id = null)
    {
        var detail = minutes is null
            ? null
            : new PlayerSeasonDetail { Usage = new PlayerUsage { Minutes = minutes.Value, Detailed = pressures is not null } };

        if (pressures is { } value)
        {
            detail!.Groups[PlayerStatGroup.Pressing] = new Dictionary<string, double> { ["PressuresAttemptedPer90"] = value };
        }

        return new ScoutedPlayer { Id = id ?? name[0], Name = name, Grade = grade, StatGroups = detail };
    }

    private void Page(params ScoutedPlayer[] players)
    {
        _game.GetPlayersAsync(default, default, default, default!, default, default, default, default, default, default)
            .ReturnsForAnyArgs(new ScoutedPlayerPage { Players = [.. players], Total = players.Length });
    }

    [Fact]
    public async Task Recommendations_are_cut_by_minutes_and_ranked_by_the_stat_with_those_lacking_it_last()
    {
        Page(
            Player("Ana", 1200, 8.1, grade: 3),
            Player("Bia", 400, 12.0, grade: 11),
            Player("Cris", 2000, null, grade: 12),
            Player("Dani", 950, 9.4, grade: 1),
            Player("Edu", null, null, grade: 9),
            Player("Fabi", 30, null, grade: 8));

        var list = (await Service().GetPlayersAsync(minMinutes: 900, sortBy: "pressing.pressuresAttemptedPer90")).Value;

        // Bia (400 min) and Fabi are out, Edu has no minutes; Cris is tracked at no detail, so he has no pressing: last.
        Assert.Equal(["Dani", "Ana", "Cris"], list.Players.Select(p => p.Name));
        Assert.Equal(3, list.Matching);
        Assert.Equal(6, list.Total);
        Assert.Null(list.Scanned);
    }

    [Fact]
    public async Task The_limit_cuts_after_the_ranking()
    {
        Page(Player("Ana", 1200, 8.1), Player("Bia", 1300, 12.0), Player("Cris", 2000, 9.4));

        var list = (await Service().GetPlayersAsync(ScoutingSource.Shortlist, sortBy: "pressuresAttemptedPer90", limit: 2)).Value;

        Assert.Equal(["Bia", "Cris"], list.Players.Select(p => p.Name));
        Assert.Equal(3, list.Total);
    }

    [Fact]
    public async Task A_minutes_cut_alone_keeps_the_grade_order()
    {
        Page(Player("Low", 1000, grade: 2), Player("High", 1000, grade: 9), Player("Few", 10, grade: 12));

        var list = (await Service().GetPlayersAsync(minMinutes: 900)).Value;

        Assert.Equal(["High", "Low"], list.Players.Select(p => p.Name));
    }

    [Fact]
    public async Task A_sort_reads_its_group_too_and_a_cut_alone_reads_the_usage()
    {
        Page();
        var service = Service();

        await service.GetPlayersAsync(statGroups: ["shooting"], sortBy: "pressing.pressuresAttemptedPer90");
        await _game.Received(1).GetPlayersAsync(
            Arg.Any<ScoutingSource>(), null, Arg.Any<FocusPool>(), Arg.Any<IReadOnlyCollection<AttributeDefinition>>(), false, false, null,
            Arg.Is<ScoutedStatsRead>(read => read.Groups.SequenceEqual(new[] { PlayerStatGroup.Shooting, PlayerStatGroup.Pressing })),
            null, Arg.Any<CancellationToken>());

        await service.GetPlayersAsync(minMinutes: 500);
        await _game.Received(1).GetPlayersAsync(
            Arg.Any<ScoutingSource>(), null, Arg.Any<FocusPool>(), Arg.Any<IReadOnlyCollection<AttributeDefinition>>(), false, false, null,
            Arg.Is<ScoutedStatsRead>(read => read.Groups.Count == 0), null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Nothing_about_stats_reads_no_stats()
    {
        Page();

        await Service().GetPlayersAsync();

        await _game.Received(1).GetPlayersAsync(
            Arg.Any<ScoutingSource>(), null, Arg.Any<FocusPool>(), Arg.Any<IReadOnlyCollection<AttributeDefinition>>(), false, false, null,
            null, null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_bad_group_sort_or_cut_is_refused_without_reading_the_game()
    {
        var service = Service();

        var groups = await service.GetPlayersAsync(statGroups: ["usage"]);
        Assert.Contains("shooting", Assert.IsType<ValidationError>(groups.Errors.Single()).ErrorMessages.Single());

        var sort = await service.GetPlayersAsync(sortBy: "pressing.progressivePassesPer90");
        var error = Assert.IsType<ValidationError>(sort.Errors.Single());
        Assert.Equal("sortBy", error.PropertyName);
        Assert.Contains("pressing.pressuresAttemptedPer90", error.ErrorMessages.Single());

        foreach (var minutes in new[] { -1, ScoutingService.MaxMinutes + 1 })
        {
            Assert.Equal("minMinutes", Assert.IsType<ValidationError>((await service.GetPlayersAsync(minMinutes: minutes)).Errors.Single()).PropertyName);
        }

        await _game.DidNotReceiveWithAnyArgs().GetPlayersAsync(default, default, default, default!, default, default, default, default, default, default);
    }

    [Fact]
    public async Task A_ranked_search_scans_its_results_then_reads_only_the_best_in_full()
    {
        var service = Service();
        ScoutedSearchRow Row(int position, int id, int? minutes, double? pressures) =>
            new(position, id, Player("x", minutes, pressures).StatGroups);

        _game.ScanSearchAsync(Arg.Any<IReadOnlyCollection<PlayerStatGroup>>(), Arg.Any<int>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(new ScoutedSearchScan
            {
                Total = 4000,
                Rows = [Row(0, 100, 1500, 5.0), Row(1, 101, 200, 20.0), Row(2, 102, 1800, 9.0), Row(3, 103, null, null), Row(4, 104, 2500, 7.0)]
            });
        Page(
            Player("P102", 1800, 9.0, id: 102),
            Player("P104", 2500, 7.0, id: 104));

        var list = (await service.GetPlayersAsync(
            ScoutingSource.Search, statGroups: ["pressing", "defending"], minMinutes: 900, sortBy: "pressing.pressuresAttemptedPer90", limit: 2)).Value;

        await _game.Received(1).ScanSearchAsync(
            Arg.Is<IReadOnlyCollection<PlayerStatGroup>>(g => g.SequenceEqual(Pressing)), ScoutingService.DefaultScanLimit, false, Arg.Any<CancellationToken>());

        // The scan reads only the sort's group; the display groups come with the full read of the best two (places 2 and 4).
        await _game.Received(1).GetPlayersAsync(
            ScoutingSource.Search, null, Arg.Any<FocusPool>(), Arg.Any<IReadOnlyCollection<AttributeDefinition>>(), false, false, null,
            Arg.Is<ScoutedStatsRead>(r => r.Groups.SequenceEqual(new[] { PlayerStatGroup.Pressing, PlayerStatGroup.Defending })),
            Arg.Is<IReadOnlyList<ScoutedPlace>>(p => p.SequenceEqual(new[] { new ScoutedPlace(2, 102), new ScoutedPlace(4, 104) })), Arg.Any<CancellationToken>());

        Assert.Equal(["P102", "P104"], list.Players.Select(p => p.Name));
        Assert.Equal(4000, list.Total);
        Assert.Equal(5, list.Scanned);
        Assert.Equal(3, list.Matching);
    }

    [Fact]
    public async Task A_search_without_a_cut_or_a_sort_is_read_as_before()
    {
        Page(Player("Ana", 100, grade: 1));

        var list = (await Service().GetPlayersAsync(ScoutingSource.Search, statGroups: ["pressing"])).Value;

        await _game.DidNotReceiveWithAnyArgs().ScanSearchAsync(default!, default);
        await _game.Received(1).GetPlayersAsync(
            ScoutingSource.Search, null, Arg.Any<FocusPool>(), Arg.Any<IReadOnlyCollection<AttributeDefinition>>(), false, false,
            ScoutingService.DefaultSearchLimit, Arg.Is<ScoutedStatsRead>(r => r.Groups.Single() == PlayerStatGroup.Pressing), null, Arg.Any<CancellationToken>());
        Assert.Null(list.Scanned);
        Assert.Null(list.Matching);
    }

    [Fact]
    public async Task A_leading_minus_puts_the_lowest_first_and_the_missing_still_last()
    {
        Page(Player("Ana", 1200, 8.1), Player("Bia", 1300, 2.0), Player("Cris", 2000, null), Player("Dani", 1500, 5.0));

        var list = (await Service().GetPlayersAsync(sortBy: "-pressing.pressuresAttemptedPer90")).Value;

        Assert.Equal(["Bia", "Dani", "Ana", "Cris"], list.Players.Select(p => p.Name));
    }

    [Fact]
    public async Task Sorting_by_a_rate_holds_players_to_a_floor_unless_a_cut_is_given()
    {
        Page(Player("Few", 300, 20.0), Player("Many", 900, 5.0));
        var service = Service();

        var floored = (await service.GetPlayersAsync(sortBy: "pressing.pressuresAttemptedPer90")).Value;
        Assert.Equal(["Many"], floored.Players.Select(p => p.Name));
        Assert.Equal(ScoutingService.DefaultSortFloor, floored.MinMinutes);

        var lifted = (await service.GetPlayersAsync(sortBy: "pressing.pressuresAttemptedPer90", minMinutes: 0)).Value;
        Assert.Equal(["Few", "Many"], lifted.Players.Select(p => p.Name));
        Assert.Equal(0, lifted.MinMinutes);
    }

    [Theory]
    [InlineData("goalkeeping.saves")]
    [InlineData("cleanSheets")]
    [InlineData("expectedGoalsPrevented")]
    [InlineData("goalMistakes")]
    [InlineData("aerial.keyHeaders")]
    public async Task Sorting_by_a_total_has_no_floor(string sortBy)
    {
        Page(Player("Few", 300, 20.0), Player("Many", 900, 5.0));

        var list = (await Service().GetPlayersAsync(sortBy: sortBy)).Value;

        Assert.Null(list.MinMinutes);
        Assert.Equal(2, list.Players.Count);
    }

    [Theory]
    [InlineData("pressing.pressuresAttemptedPer90", true)]
    [InlineData("goalkeeping.savePercentage", true)]
    [InlineData("creating.openPlayCrossCompletionPercentage", true)]
    [InlineData("goalkeeping.expectedGoalsPreventedPer90", true)]
    [InlineData("goalkeeping.saves", false)]
    [InlineData("goalkeeping.savesHeld", false)]
    [InlineData("goalkeeping.cleanSheets", false)]
    [InlineData("goalkeeping.expectedGoalsPrevented", false)]
    [InlineData("defending.goalMistakes", false)]
    [InlineData("aerial.keyHeaders", false)]
    [InlineData("usage.distanceKmPer90", false)]
    [InlineData("minutes", false)]
    public void Only_per_90_rates_and_percentages_of_a_group_are_rates(string key, bool isRate)
    {
        Assert.Equal(isRate, PlayerStatKeys.Resolve(key)!.IsRate);
    }

    [Fact]
    public async Task Sorting_by_a_usage_number_or_not_sorting_has_no_floor()
    {
        Page(Player("Few", 300, 20.0), Player("Many", 900, 5.0));
        var service = Service();

        var byMinutes = (await service.GetPlayersAsync(sortBy: "minutes")).Value;
        Assert.Equal(["Many", "Few"], byMinutes.Players.Select(p => p.Name));
        Assert.Null(byMinutes.MinMinutes);

        Assert.Null((await service.GetPlayersAsync()).Value.MinMinutes);
    }

    [Fact]
    public async Task A_cut_of_zero_keeps_players_with_zero_minutes_but_not_those_without_minutes_data()
    {
        Page(Player("Zero", 0), Player("Some", 10), Player("Unknown", null));

        var list = (await Service().GetPlayersAsync(minMinutes: 0)).Value;

        Assert.Equal(["Zero", "Some"], list.Players.Select(p => p.Name).Order(StringComparer.Ordinal).Reverse());
        Assert.DoesNotContain(list.Players, p => p.Name == "Unknown");
        Assert.Equal(2, list.Matching);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(ScoutingService.MaxScanLimit + 1)]
    public async Task A_scan_limit_out_of_range_is_refused(int scanLimit)
    {
        var result = await Service().GetPlayersAsync(ScoutingSource.Search, minMinutes: 900, scanLimit: scanLimit);

        Assert.Equal("scanLimit", Assert.IsType<ValidationError>(result.Errors.Single()).PropertyName);
    }

    // #192: a search of 1218 free agents whose played minutes sit past the first 500 in the game's order came back empty, without a word.
    [Fact]
    public async Task A_scan_that_stops_short_of_the_search_says_so_and_how_to_widen_it()
    {
        _game.ScanSearchAsync(default!, default, default).ReturnsForAnyArgs(
            new ScoutedSearchScan { Total = 1218, Rows = [new ScoutedSearchRow(0, 1, Player("a", 0).StatGroups), new ScoutedSearchRow(1, 2, Player("b", 0).StatGroups)] });
        Page();

        var list = (await Service().GetPlayersAsync(ScoutingSource.Search, minMinutes: 1000, scanLimit: 2)).Value;

        var warning = Assert.Single(list.Warnings!, w => w.Contains("scanLimit", StringComparison.Ordinal));
        Assert.Contains("2 of the 1218", warning, StringComparison.Ordinal);
        Assert.Contains(ScoutingService.MaxScanLimit.ToString(System.Globalization.CultureInfo.InvariantCulture), warning, StringComparison.Ordinal);
    }

    // At the most a scan reads, raising scanLimit can't help: only a narrower search can.
    [Fact]
    public async Task A_scan_at_the_most_it_reads_says_to_narrow_the_search()
    {
        _game.ScanSearchAsync(default!, default, default).ReturnsForAnyArgs(
            new ScoutedSearchScan
            {
                Total = 9000,
                Rows = [.. Enumerable.Range(0, ScoutingService.MaxScanLimit).Select(i => new ScoutedSearchRow(i, i + 1, Player("a", 0).StatGroups))]
            });
        Page();

        var list = (await Service().GetPlayersAsync(ScoutingSource.Search, minMinutes: 1000, scanLimit: ScoutingService.MaxScanLimit)).Value;

        var warning = Assert.Single(list.Warnings!, w => w.Contains($"{ScoutingService.MaxScanLimit} of the 9000", StringComparison.Ordinal));
        Assert.Contains("narrow the search", warning, StringComparison.Ordinal);
        Assert.DoesNotContain("Pass scanLimit", warning, StringComparison.Ordinal);
    }

    // A scan that ends before its limit and the total (the search shrank meanwhile) isn't helped by a wider scanLimit.
    [Fact]
    public async Task A_scan_cut_short_by_the_search_does_not_ask_for_a_wider_scan_limit()
    {
        _game.ScanSearchAsync(default!, default, default).ReturnsForAnyArgs(
            new ScoutedSearchScan { Total = 1218, Rows = [new ScoutedSearchRow(0, 1, Player("a", 0).StatGroups), new ScoutedSearchRow(1, 2, Player("b", 0).StatGroups)] });
        Page();

        var list = (await Service().GetPlayersAsync(ScoutingSource.Search, minMinutes: 1000)).Value;

        var warning = Assert.Single(list.Warnings!, w => w.Contains("2 of the 1218", StringComparison.Ordinal));
        Assert.Contains("shorter than it said", warning, StringComparison.Ordinal);
        Assert.DoesNotContain("Pass scanLimit", warning, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_scan_that_covers_the_whole_search_adds_no_warning()
    {
        _game.ScanSearchAsync(default!, default, default).ReturnsForAnyArgs(
            new ScoutedSearchScan { Total = 2, Rows = [new ScoutedSearchRow(0, 1, Player("a", 1500).StatGroups), new ScoutedSearchRow(1, 2, Player("b", 0).StatGroups)] });
        Page(Player("a", 1500, id: 1));

        var list = (await Service().GetPlayersAsync(ScoutingSource.Search, minMinutes: 1000)).Value;

        Assert.DoesNotContain(list.Warnings ?? [], w => w.Contains("scanLimit", StringComparison.Ordinal));
    }

    [Fact]
    public void The_default_scan_reads_a_search_of_over_a_thousand_players_whole()
    {
        Assert.True(ScoutingService.DefaultScanLimit >= 1500);
        Assert.True(ScoutingService.MaxScanLimit >= 3 * 1000);
    }

    [Fact]
    public async Task The_scan_limit_is_passed_to_the_scan_and_the_moved_count_comes_back()
    {
        _game.ScanSearchAsync(default!, default, default).ReturnsForAnyArgs(
            new ScoutedSearchScan { Total = 5000, Rows = [new ScoutedSearchRow(0, 1, Player("a", 1000, 1.0).StatGroups), new ScoutedSearchRow(1, 2, Player("b", 1000, 2.0).StatGroups)] });
        _game.GetPlayersAsync(default, default, default, default!, default, default, default, default, default, default)
            .ReturnsForAnyArgs(new ScoutedPlayerPage { Players = [Player("b", 1000, 2.0, id: 2)], Total = 5000, Moved = 1 });

        var list = (await Service().GetPlayersAsync(ScoutingSource.Search, sortBy: "pressing.pressuresAttemptedPer90", scanLimit: 1000)).Value;

        await _game.Received(1).ScanSearchAsync(Arg.Any<IReadOnlyCollection<PlayerStatGroup>>(), 1000, false, Arg.Any<CancellationToken>());
        Assert.Equal(1, list.Moved);
        Assert.Equal(["b"], list.Players.Select(p => p.Name));
    }

    [Fact]
    public async Task A_search_cut_by_minutes_alone_takes_the_best_graded_over_the_cut_not_the_first()
    {
        _game.ScanSearchAsync(default!, default, default, default).ReturnsForAnyArgs(new ScoutedSearchScan
        {
            Total = 3,
            Rows =
            [
                new ScoutedSearchRow(0, 1, Player("a", 1000).StatGroups, Grade: 2),
                new ScoutedSearchRow(1, 2, Player("b", 1000).StatGroups, Grade: 12),
                new ScoutedSearchRow(2, 3, Player("c", 100).StatGroups, Grade: 20)
            ]
        });
        Page(Player("b", 1000, id: 2, grade: 12));

        var list = (await Service().GetPlayersAsync(ScoutingSource.Search, minMinutes: 900, limit: 1)).Value;

        await _game.Received(1).ScanSearchAsync(Arg.Any<IReadOnlyCollection<PlayerStatGroup>>(), Arg.Any<int>(), true, Arg.Any<CancellationToken>());
        await _game.Received(1).GetPlayersAsync(
            ScoutingSource.Search, null, Arg.Any<FocusPool>(), Arg.Any<IReadOnlyCollection<AttributeDefinition>>(), false, false, null,
            Arg.Any<ScoutedStatsRead>(), Arg.Is<IReadOnlyList<ScoutedPlace>>(p => p.SequenceEqual(new[] { new ScoutedPlace(1, 2) })), Arg.Any<CancellationToken>());
        Assert.Equal(["b"], list.Players.Select(p => p.Name));
        Assert.Equal(2, list.Matching);
    }

    [Fact]
    public async Task A_ranked_search_with_nobody_over_the_cut_still_answers_with_its_total()
    {
        var service = Service();
        _game.ScanSearchAsync(default!, default, default).ReturnsForAnyArgs(
            new ScoutedSearchScan { Total = 50, Rows = [new ScoutedSearchRow(0, 1, Player("a", 10, 1.0).StatGroups)] });
        Page();

        var list = (await service.GetPlayersAsync(ScoutingSource.Search, minMinutes: 900)).Value;

        Assert.Empty(list.Players);
        Assert.Equal(50, list.Total);
        Assert.Equal(0, list.Matching);
        await _game.Received(1).GetPlayersAsync(
            ScoutingSource.Search, null, Arg.Any<FocusPool>(), Arg.Any<IReadOnlyCollection<AttributeDefinition>>(), false, false, null,
            Arg.Any<ScoutedStatsRead>(), Arg.Is<IReadOnlyList<ScoutedPlace>>(p => p.Count == 0), Arg.Any<CancellationToken>());
    }

    // --- The client: pages and places read from the plugin -----------------------------------------------------------

    private static ScoutingBridgeClient Client(FakeSearch plugin, RecordingLogger<ScoutingBridgeClient>? logger = null)
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(plugin) { BaseAddress = new Uri("http://localhost:5121") });
        var bridge = new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState());
        return new ScoutingBridgeClient(bridge, new GameVocabulary(bridge), new RemovedFocusLog(), new SearchPositions(), logger ?? new RecordingLogger<ScoutingBridgeClient>());
    }

    [Fact]
    public async Task The_scan_reads_the_results_in_pages_with_only_the_ids_and_the_season_numbers()
    {
        var plugin = new FakeSearch(total: 250);

        var scan = await Client(plugin).ScanSearchAsync(Pressing, 1000);

        Assert.Equal(250, scan.Total);
        Assert.Equal(250, scan.Rows.Count);
        Assert.Equal(Enumerable.Range(0, 250), scan.Rows.Select(row => row.Position));
        Assert.Equal(1000 + 7, scan.Rows[7].Id);
        Assert.Equal(1000 + 7 * 10, scan.Rows[7].Detail!.Usage.Minutes);
        Assert.Equal(["0:100", "100:100", "200:100"], plugin.Pages);
        Assert.Equal(
            [GameConstants.UniqueId, .. PlayerStatConstants.PathsFor(Pressing, withUsage: true)],
            plugin.LastProps);
        Assert.DoesNotContain(ScoutingConstants.Grade, plugin.LastProps!);
    }

    [Fact]
    public async Task A_scan_for_a_grade_ranking_reads_the_grade_too()
    {
        var plugin = new FakeSearch(total: 20);

        var scan = await Client(plugin).ScanSearchAsync([], 1000, withGrade: true);

        Assert.Contains(ScoutingConstants.Grade, plugin.LastProps!);
        Assert.Equal(7 % 5, scan.Rows[7].Grade);
    }

    [Fact]
    public async Task The_scan_stops_at_its_limit()
    {
        var plugin = new FakeSearch(total: 5000);

        var scan = await Client(plugin).ScanSearchAsync(Pressing, 250);

        Assert.Equal(5000, scan.Total);
        Assert.Equal(250, scan.Rows.Count);
        Assert.Equal(["0:100", "100:100", "200:50"], plugin.Pages);
    }

    private static List<ScoutedPlace> Places(params int[] positions) => positions.Select(p => new ScoutedPlace(p, 1000 + p)).ToList();

    private static Task<ScoutedPlayerPage> ReadPlaces(
        FakeSearch plugin, List<ScoutedPlace> places, RecordingLogger<ScoutingBridgeClient>? logger = null)
    {
        return Client(plugin, logger).GetPlayersAsync(
            ScoutingSource.Search, null, FocusPool.Recommended, [], false, false, null, new ScoutedStatsRead(Pressing), places);
    }

    [Fact]
    public async Task Places_a_few_apart_are_read_as_one_run_and_the_players_between_are_dropped()
    {
        var plugin = new FakeSearch(total: 400);

        var page = await ReadPlaces(plugin, Places(9, 3, 4, 5, 200, 12));

        // 3-5 and 9-12 (gaps of up to 5 places) are one run of 3..12; 200 is far off and read alone.
        Assert.Equal(["3:10", "200:1"], plugin.PlacePages);
        Assert.Equal([1003, 1004, 1005, 1009, 1012, 1200], page.Players.Select(p => p.Id));
        Assert.Equal(400, page.Total);
        Assert.Equal(0, page.Moved);
        Assert.Equal(1000 + 9 * 10, page.Players[3].StatGroups!.Usage.Minutes);
        Assert.Contains(PlayerStatGroup.Pressing, page.Players[3].StatGroups!.Groups.Keys);
        Assert.Empty(plugin.ById);
    }

    [Fact]
    public async Task Places_far_apart_are_read_apart()
    {
        var plugin = new FakeSearch(total: 400);

        await ReadPlaces(plugin, Places(3, 20, 40));

        Assert.Equal(["3:1", "20:1", "40:1"], plugin.PlacePages);
    }

    [Theory]
    [InlineData(9, new[] { "3:7" })]
    [InlineData(10, new[] { "3:1", "10:1" })]
    public async Task Places_six_apart_are_one_run_and_seven_apart_are_two(int second, string[] reads)
    {
        var plugin = new FakeSearch(total: 400);

        var page = await ReadPlaces(plugin, Places(3, second));

        Assert.Equal(reads, plugin.PlacePages);
        Assert.Equal([1003, 1000 + second], page.Players.Select(p => p.Id));
    }

    [Fact]
    public async Task Past_ten_players_out_of_place_the_rest_are_counted_as_moved_without_a_look_up()
    {
        // Every place now holds another player: the first ten are looked for by id (and found), the other two are not.
        var plugin = new FakeSearch(total: 2000, shift: 1);
        var places = Enumerable.Range(0, 12).Select(i => new ScoutedPlace(i * 100, 1000 + i * 100)).ToList();

        var page = await ReadPlaces(plugin, places);

        Assert.Equal(10, plugin.ById.Count);
        Assert.Equal(places.Take(10).Select(p => p.Id), plugin.ById);
        Assert.Equal(10, page.Players.Count);
        Assert.Equal(2, page.Moved);
    }

    [Fact]
    public async Task A_player_counted_as_moved_because_the_game_did_not_answer_is_logged()
    {
        var plugin = new FakeSearch(total: 400, shift: 2, gone: 1010) { TimesOut = [1004] };
        var logger = new RecordingLogger<ScoutingBridgeClient>();

        var page = await ReadPlaces(plugin, [new ScoutedPlace(3, 1003), new ScoutedPlace(4, 1004), new ScoutedPlace(10, 1010)], logger);

        Assert.Equal([1003], page.Players.Select(p => p.Id));
        Assert.Equal(2, page.Moved);

        // Only the timeout is logged: a player the search no longer holds (1010) is an ordinary move.
        var warning = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, warning.Level);
        Assert.Contains("1004", warning.Message);
    }

    [Fact]
    public async Task A_player_who_moved_in_the_search_is_found_by_his_id_or_counted_as_moved()
    {
        // The search changed since the ranking: every place now holds the player 2 places further on. 1004 is still in it
        // (the selector finds him), 1010 is gone.
        var plugin = new FakeSearch(total: 400, shift: 2, gone: 1010);

        var page = await ReadPlaces(plugin, [new ScoutedPlace(3, 1003), new ScoutedPlace(4, 1004), new ScoutedPlace(10, 1010)]);

        Assert.Equal([1003, 1004], page.Players.Select(p => p.Id));
        Assert.Equal(1, page.Moved);
        Assert.Equal([1003, 1004, 1010], plugin.ById);
    }

    [Fact]
    public async Task A_read_by_place_does_not_wait_for_the_search_again()
    {
        var plugin = new FakeSearch(total: 400);

        await ReadPlaces(plugin, Places(3));

        Assert.Equal(0, plugin.Finishes);
    }

    [Fact]
    public async Task No_places_read_no_players_but_still_the_totals_and_the_search_state()
    {
        var plugin = new FakeSearch(total: 400);

        var page = await Client(plugin).GetPlayersAsync(
            ScoutingSource.Search, null, FocusPool.Recommended, [], false, false, null, new ScoutedStatsRead([]), new List<ScoutedPlace>());

        Assert.Empty(page.Players);
        Assert.Equal(400, page.Total);
        Assert.NotNull(page.Search);
    }

    [Fact]
    public async Task A_short_list_reads_its_stat_paths_with_the_scouting_ones()
    {
        var plugin = new FakeSearch(total: 3);

        await Client(plugin).GetPlayersAsync(
            ScoutingSource.Recommendations, null, FocusPool.Recommended, [], false, false, null, new ScoutedStatsRead(Pressing));

        Assert.Contains(GameConstants.Minutes, plugin.LastProps!);
        Assert.Contains("PressuresAttempted", plugin.LastProps!);
        Assert.Contains(ScoutingConstants.Grade, plugin.LastProps!);
    }

    [Fact]
    public async Task Without_a_stat_read_the_stat_paths_are_not_asked_for()
    {
        var plugin = new FakeSearch(total: 3);

        await Client(plugin).GetPlayersAsync(ScoutingSource.Recommendations, null, FocusPool.Recommended, [], false, false);

        Assert.DoesNotContain(GameConstants.Minutes, plugin.LastProps!);
    }

    // --- The tool: the query the MCP tool sends ----------------------------------------------------------------------

    [Fact]
    public async Task The_tool_sends_each_stat_group_the_cut_and_the_sort()
    {
        var handler = new RecordingHandler("{}");
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient("FootballManagerApi").Returns(_ => new HttpClient(handler) { BaseAddress = new Uri("http://localhost:5120") });

        await ScoutingTools.GetScoutedPlayers(
            factory, "search", statGroups: [StatGroup.Pressing, StatGroup.Defending], minMinutes: 900, sortBy: "-pressing.pressuresAttemptedPer90", limit: 20, scanLimit: 300);
        await ScoutingTools.GetScoutedPlayers(factory);

        var query = handler.Requests[0].Uri!.Query;
        Assert.Contains("&statGroups=pressing&statGroups=defending", query);
        Assert.Contains("&minMinutes=900", query);
        Assert.Contains("&sortBy=-pressing.pressuresAttemptedPer90", query);
        Assert.Contains("&limit=20", query);
        Assert.Contains("&scanLimit=300", query);
        Assert.DoesNotContain("statGroups", handler.Requests[1].Uri!.Query);
        Assert.DoesNotContain("sortBy", handler.Requests[1].Uri!.Query);
        Assert.DoesNotContain("minMinutes", handler.Requests[1].Uri!.Query);
    }

    // The plugin with a search of `total` results: the player at place k is 1000+k+shift, with 1000+10(k+shift) minutes
    // (and the numbers to have been tracked). A shifted search is one that changed since it was ranked; ids in `gone`
    // are not in it any more, which the id selector answers with an error.
    private sealed class FakeSearch(int total, int shift = 0, params int[] gone) : HttpMessageHandler
    {
        private const string Enums =
            "{\"FM.UI.TacticalStyles\":{\"Balanced\":0},\"FM.UI.TacticMentalities\":{\"Cautious\":1}," +
            "\"FM.UI.Formation\":{\"Formation442\":10},\"FM.UI.InPossessionRole\":{\"NoRole\":0}," +
            "\"FM.UI.OutOfPossessionRole\":{\"OPNoRole\":0},\"FM.UI.PlayerStatusFlag\":{\"Injured\":1}}";

        public List<string> Pages { get; } = [];
        public List<string> PlacePages { get; } = [];
        public List<int> ById { get; } = [];
        public int[] TimesOut { get; init; } = [];
        public int Finishes { get; private set; }
        public List<string>? LastProps { get; private set; }

        private static string Values(int id)
        {
            var k = id - 1000;
            return "{\"UniqueId\":" + id + ",\"Name\":\"Player " + id + "\",\"Minutes\":{\"PropertyValue\":" + (1000 + 10 * k) + ",\"Count\":10}," +
                   "\"Appearances\":20,\"DistanceRan\":{\"PropertyValue\":" + (k + 100) + ",\"Count\":10}," +
                   "\"PossessionLost\":{\"PropertyValue\":50,\"Count\":10},\"PressuresAttempted\":{\"PropertyValue\":" + (k + 1) + ",\"Count\":10}," +
                   "\"PressuresCompleted\":{\"PropertyValue\":1,\"Count\":10},\"ScoutRecommendationGrade\":" + (k % 5) + "}";
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.PathAndQuery;
            var query = System.Web.HttpUtility.ParseQueryString(request.RequestUri.Query);
            var status = HttpStatusCode.OK;
            string body;

            if (path.StartsWith("/enums"))
            {
                body = Enums;
            }
            else if (query["base"] is { } selector && selector.Contains("UniqueId="))
            {
                var id = int.Parse(selector[(selector.IndexOf("UniqueId=", StringComparison.Ordinal) + 9)..].TrimEnd(']'));
                ById.Add(id);

                if (TimesOut.Contains(id))
                {
                    throw new TaskCanceledException("The read by id timed out.");
                }

                if (gone.Contains(id))
                {
                    status = HttpStatusCode.InternalServerError;
                    body = "{}";
                }
                else
                {
                    body = "{\"values\":" + Values(id) + "}";
                }
            }
            else if (query["list"] is null)
            {
                body = "{\"values\":{\"SearchStatus\":\"done\"}}";
            }
            else
            {
                var skip = int.Parse(query["skip"] ?? "0");
                var take = int.Parse(query["take"] ?? total.ToString());
                var props = query["props"]!.Split(',').ToList();

                if (take > 0)
                {
                    LastProps = props;
                    (props.Contains(ScoutingConstants.Grade) ? PlacePages : Pages).Add($"{skip}:{take}");
                }
                else
                {
                    Finishes++;
                }

                var count = Math.Max(0, Math.Min(take, total - skip));
                var items = Enumerable.Range(skip, count).Select(k => "{\"values\":" + Values(1000 + k + shift) + "}");
                body = "{\"count\":" + count + ",\"total\":" + total + ",\"items\":[" + string.Join(',', items) + "]}";
            }

            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }
}
