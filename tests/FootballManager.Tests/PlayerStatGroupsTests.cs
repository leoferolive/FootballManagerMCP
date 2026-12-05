using System.Text.Json;
using FootballManager.Api.Responses.Players;
using FootballManager.Domain.Players;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos.Players;
using FootballManager.Infrastructure.Mappings;
using Mapster;

namespace FootballManager.Tests;

// The stat groups a player's season is read in. The fixtures are the plugin's own answers for three players of an FM27
// 27.1.1 save in Portuguese (Portugal) (a left back, a goalkeeper and a substitute with 60 minutes),
// asked for every group's paths with the user's team as context, as the squad read does.
public class PlayerStatGroupsTests
{
    private const string LeftBack = """
        {"Name":"Patryck Lanza","Appearances":32,"Minutes":{"PropertyValue":2098,"Count":32},"ExpectedAssists":{"PropertyValue":9.45,"Count":32},"NonPenaltyExpectedGoals":{"PropertyValue":4.3,"Count":32},"ShotsPer90":{"PropertyValue":1.9304099142040039,"Count":1},"GoalsPer90":{"PropertyValue":0.25738798856053385,"Count":1},"ExpectedGoalsPer90":{"PropertyValue":0.18446139180171592,"Count":1},"ShotsOnTargetPer90":{"PropertyValue":0.9866539561487131,"Count":1},"ShotsOutsideBoxPer90":{"PropertyValue":0.686367969494757,"Count":32},"AssistsPer90":{"PropertyValue":0.4718779790276454,"Count":1},"OpenPlayKeyPassesPer90":{"PropertyValue":3.474737845567207,"Count":32},"ChancesCreatedPer90":{"PropertyValue":1.0295519542421354,"Count":1},"DribblesMadePer90":{"PropertyValue":3.2602478551000953,"Count":32},"CrossAttemptsPer90":{"PropertyValue":10.510009532888466,"Count":1},"CrossesCompletedPer90":{"PropertyValue":2.5738798856053386,"Count":1},"OpenPlayCrossCompletionPercentage":{"PropertyValue":27,"Count":32},"FoulsAgainst":{"PropertyValue":22,"Count":32},"ProgressivePassesPer90":{"PropertyValue":9.952335557673976,"Count":32},"TacklesCompletedPer90":{"PropertyValue":1.3298379408960916,"Count":32},"TackleCompletionPercentage":{"PropertyValue":79,"Count":32},"KeyTacklesPer90":{"PropertyValue":0.04289799809342231,"Count":1},"InterceptionsPer90":{"PropertyValue":4.07530981887512,"Count":1},"BlocksPer90":{"PropertyValue":0.5147759771210677,"Count":1},"ShotsBlockedDefendingPer90":{"PropertyValue":0.3431839847473785,"Count":32},"ClearancesPer90":{"PropertyValue":0.9866539561487131,"Count":32},"PossessionWonPer90":{"PropertyValue":10.724499523355577,"Count":1},"PossessionLostPer90":{"PropertyValue":15.529075309818875,"Count":1},"GoalMistakes":{"PropertyValue":1,"Count":32},"FoulsMade":{"PropertyValue":21,"Count":32},"PressuresAttemptedPer90":{"PropertyValue":7.764537654909438,"Count":32},"PressuresCompletedPer90":{"PropertyValue":2.3164918970448047,"Count":32},"HeaderAttemptsPer90":{"PropertyValue":3.045757864632984,"Count":1},"HeadersCompletedPer90":{"PropertyValue":1.9304099142040039,"Count":1},"HeaderCompletionPercentage":{"PropertyValue":63,"Count":32},"KeyHeaders":{"PropertyValue":6,"Count":32},"DistanceRanPer90":{"PropertyValue":13.384175300598145,"Count":1},"SprintsPer90":{"PropertyValue":23.55100095328885,"Count":32},"TotalSaves":{"PropertyValue":0,"Count":0},"SavesHeld":{"PropertyValue":0,"Count":0},"SavesParried":{"PropertyValue":0,"Count":0},"SavesTipped":{"PropertyValue":0,"Count":0},"TotalSavePercentage":{"PropertyValue":0,"Count":0},"TotalExpectedSavePercentage":{"PropertyValue":0,"Count":0},"ExpectedGoalsPrevented":{"PropertyValue":0,"Count":0},"ExpectedGoalsPreventedPer90":{"PropertyValue":0,"Count":0},"CleanSheets":{"PropertyValue":0,"Count":0},"ConcededPer90":{"PropertyValue":0,"Count":0}}
        """;

    private const string Goalkeeper = """
        {"Name":"Saulo","Appearances":25,"Minutes":{"PropertyValue":2250,"Count":25},"ExpectedAssists":{"PropertyValue":0,"Count":25},"NonPenaltyExpectedGoals":{"PropertyValue":0,"Count":25},"ShotsPer90":{"PropertyValue":0,"Count":0},"GoalsPer90":{"PropertyValue":0,"Count":0},"ExpectedGoalsPer90":{"PropertyValue":0,"Count":1},"ShotsOnTargetPer90":{"PropertyValue":0,"Count":0},"ShotsOutsideBoxPer90":{"PropertyValue":0,"Count":0},"AssistsPer90":{"PropertyValue":0,"Count":0},"OpenPlayKeyPassesPer90":{"PropertyValue":0,"Count":25},"ChancesCreatedPer90":{"PropertyValue":0,"Count":0},"DribblesMadePer90":{"PropertyValue":0,"Count":0},"CrossAttemptsPer90":{"PropertyValue":0,"Count":0},"CrossesCompletedPer90":{"PropertyValue":0,"Count":0},"OpenPlayCrossCompletionPercentage":{"PropertyValue":0,"Count":0},"FoulsAgainst":{"PropertyValue":0,"Count":25},"ProgressivePassesPer90":{"PropertyValue":0.16,"Count":25},"TacklesCompletedPer90":{"PropertyValue":0,"Count":0},"TackleCompletionPercentage":{"PropertyValue":0,"Count":0},"KeyTacklesPer90":{"PropertyValue":0,"Count":1},"InterceptionsPer90":{"PropertyValue":0.6,"Count":1},"BlocksPer90":{"PropertyValue":0,"Count":0},"ShotsBlockedDefendingPer90":{"PropertyValue":0,"Count":0},"ClearancesPer90":{"PropertyValue":0.52,"Count":25},"PossessionWonPer90":{"PropertyValue":8.32,"Count":1},"PossessionLostPer90":{"PropertyValue":0.4,"Count":1},"GoalMistakes":{"PropertyValue":1,"Count":25},"FoulsMade":{"PropertyValue":0,"Count":25},"PressuresAttemptedPer90":{"PropertyValue":0,"Count":25},"PressuresCompletedPer90":{"PropertyValue":0,"Count":25},"HeaderAttemptsPer90":{"PropertyValue":0,"Count":0},"HeadersCompletedPer90":{"PropertyValue":0,"Count":0},"HeaderCompletionPercentage":{"PropertyValue":0,"Count":0},"KeyHeaders":{"PropertyValue":0,"Count":25},"DistanceRanPer90":{"PropertyValue":6.544000625610352,"Count":1},"SprintsPer90":{"PropertyValue":0.12,"Count":25},"TotalSaves":{"PropertyValue":64,"Count":25},"SavesHeld":{"PropertyValue":25,"Count":25},"SavesParried":{"PropertyValue":29,"Count":25},"SavesTipped":{"PropertyValue":10,"Count":25},"TotalSavePercentage":{"PropertyValue":70,"Count":25},"TotalExpectedSavePercentage":{"PropertyValue":86,"Count":25},"ExpectedGoalsPrevented":{"PropertyValue":-8.22,"Count":25},"ExpectedGoalsPreventedPer90":{"PropertyValue":-0.32880000000000004,"Count":25},"CleanSheets":{"PropertyValue":7,"Count":25},"ConcededPer90":{"PropertyValue":1.2,"Count":1}}
        """;

    // A substitute with one appearance of 60 minutes this season.
    private const string Substitute = """
        {"Name":"Werton","Appearances":1,"Minutes":{"PropertyValue":60,"Count":1},"ExpectedAssists":{"PropertyValue":0,"Count":1},"NonPenaltyExpectedGoals":{"PropertyValue":0.09,"Count":1},"ShotsPer90":{"PropertyValue":0,"Count":0},"GoalsPer90":{"PropertyValue":0,"Count":0},"ExpectedGoalsPer90":{"PropertyValue":0,"Count":0},"ShotsOnTargetPer90":{"PropertyValue":0,"Count":0},"ShotsOutsideBoxPer90":{"PropertyValue":0,"Count":0},"AssistsPer90":{"PropertyValue":0,"Count":0},"OpenPlayKeyPassesPer90":{"PropertyValue":0,"Count":0},"ChancesCreatedPer90":{"PropertyValue":0,"Count":0},"DribblesMadePer90":{"PropertyValue":0,"Count":0},"CrossAttemptsPer90":{"PropertyValue":0,"Count":0},"CrossesCompletedPer90":{"PropertyValue":0,"Count":0},"OpenPlayCrossCompletionPercentage":{"PropertyValue":0,"Count":1},"FoulsAgainst":{"PropertyValue":0,"Count":1},"ProgressivePassesPer90":{"PropertyValue":0,"Count":0},"TacklesCompletedPer90":{"PropertyValue":0,"Count":0},"TackleCompletionPercentage":{"PropertyValue":0,"Count":0},"KeyTacklesPer90":{"PropertyValue":0,"Count":0},"InterceptionsPer90":{"PropertyValue":0,"Count":0},"BlocksPer90":{"PropertyValue":0,"Count":0},"ShotsBlockedDefendingPer90":{"PropertyValue":0,"Count":0},"ClearancesPer90":{"PropertyValue":0,"Count":0},"PossessionWonPer90":{"PropertyValue":0,"Count":0},"PossessionLostPer90":{"PropertyValue":0,"Count":0},"GoalMistakes":{"PropertyValue":0,"Count":1},"FoulsMade":{"PropertyValue":3,"Count":1},"PressuresAttemptedPer90":{"PropertyValue":0,"Count":0},"PressuresCompletedPer90":{"PropertyValue":0,"Count":0},"HeaderAttemptsPer90":{"PropertyValue":0,"Count":0},"HeadersCompletedPer90":{"PropertyValue":0,"Count":0},"HeaderCompletionPercentage":{"PropertyValue":0,"Count":1},"KeyHeaders":{"PropertyValue":0,"Count":1},"DistanceRanPer90":{"PropertyValue":0,"Count":0},"SprintsPer90":{"PropertyValue":0,"Count":0},"TotalSaves":{"PropertyValue":0,"Count":0},"SavesHeld":{"PropertyValue":0,"Count":0},"SavesParried":{"PropertyValue":0,"Count":0},"SavesTipped":{"PropertyValue":0,"Count":0},"TotalSavePercentage":{"PropertyValue":0,"Count":0},"TotalExpectedSavePercentage":{"PropertyValue":0,"Count":0},"ExpectedGoalsPrevented":{"PropertyValue":0,"Count":0},"ExpectedGoalsPreventedPer90":{"PropertyValue":0,"Count":0},"CleanSheets":{"PropertyValue":0,"Count":0},"ConcededPer90":{"PropertyValue":0,"Count":0}}
        """;

    private readonly TypeAdapterConfig _config = new();

    public PlayerStatGroupsTests()
    {
        new MappingConfig().Register(_config);
        new Api.Mappings.MappingConfig().Register(_config);
    }

    private static BridgePlayerDto Read(string json)
    {
        return JsonSerializer.Deserialize<BridgePlayerDto>(json)!;
    }

    private Player Map(string json)
    {
        return Read(json).Adapt<Player>(_config);
    }

    [Fact]
    public void An_outfield_player_has_each_group_asked_for_with_the_minutes_behind_it()
    {
        var groups = Map(LeftBack).StatGroups!;

        Assert.Equal(
            [PlayerStatGroup.Shooting, PlayerStatGroup.Creating, PlayerStatGroup.Passing, PlayerStatGroup.Defending,
             PlayerStatGroup.Pressing, PlayerStatGroup.Aerial, PlayerStatGroup.Physical, PlayerStatGroup.Usage],
            groups.Keys);
        Assert.Equal(2098, groups[PlayerStatGroup.Usage]["Minutes"]);
        Assert.Equal(32, groups[PlayerStatGroup.Usage]["Appearances"]);

        // The game's own per-90 figures and percentages (0-100), as it keeps them.
        Assert.Equal(9.95, groups[PlayerStatGroup.Passing]["ProgressivePassesPer90"], 2);
        Assert.Equal(1.33, groups[PlayerStatGroup.Defending]["TacklesCompletedPer90"], 2);
        Assert.Equal(79, groups[PlayerStatGroup.Defending]["TackleCompletionPercentage"]);
        Assert.Equal(10.72, groups[PlayerStatGroup.Defending]["PossessionWonPer90"], 2);
        Assert.Equal(7.76, groups[PlayerStatGroup.Pressing]["PressuresAttemptedPer90"], 2);
        Assert.Equal(63, groups[PlayerStatGroup.Aerial]["HeaderCompletionPercentage"]);
        Assert.Equal(13.38, groups[PlayerStatGroup.Physical]["DistanceRanPer90"], 2);

        // Shots per 90 is also one of the season's numbers, read as a typed property.
        Assert.Equal(1.93, groups[PlayerStatGroup.Shooting]["ShotsPer90"], 2);
    }

    [Fact]
    public void Rates_the_game_leaves_out_are_worked_out_from_its_totals_and_the_minutes()
    {
        var groups = Map(LeftBack).StatGroups!;

        // 4.3 non-penalty xG and 9.45 xA over 2098 minutes; 21 fouls made and 22 won.
        Assert.Equal(4.3 / 2098 * 90, groups[PlayerStatGroup.Shooting]["NonPenaltyExpectedGoalsPer90"], 6);
        Assert.Equal((4.3 + 9.45) / 2098 * 90, groups[PlayerStatGroup.Shooting]["NonPenaltyExpectedGoalsPlusExpectedAssistsPer90"], 6);
        Assert.Equal(9.45 / 2098 * 90, groups[PlayerStatGroup.Creating]["ExpectedAssistsPer90"], 6);
        Assert.Equal(22.0 / 2098 * 90, groups[PlayerStatGroup.Creating]["FoulsAgainstPer90"], 6);
        Assert.Equal(21.0 / 2098 * 90, groups[PlayerStatGroup.Defending]["FoulsPer90"], 6);

        // Pressures completed over attempted, from the per-90 rates, which share the minutes.
        var player = Read(LeftBack);
        var attempted = player.AttributeBounds["PressuresAttemptedPer90"].GetProperty("PropertyValue").GetDouble();
        var completed = player.AttributeBounds["PressuresCompletedPer90"].GetProperty("PropertyValue").GetDouble();
        Assert.Equal(completed / attempted * 100, groups[PlayerStatGroup.Pressing]["PressureSuccessPercentage"], 6);
        Assert.InRange(groups[PlayerStatGroup.Pressing]["PressureSuccessPercentage"], 29, 30);
    }

    [Fact]
    public void What_the_game_answers_with_zero_is_left_out_not_read_as_a_measurement()
    {
        var groups = Map(LeftBack).StatGroups!;

        // An outfield player saved nothing: no goalkeeping group at all, and no zeroes inside the others.
        Assert.DoesNotContain(PlayerStatGroup.Goalkeeping, groups.Keys);
        Assert.All(groups.Values.SelectMany(group => group.Values), value => Assert.NotEqual(0, value));
    }

    [Fact]
    public void A_goalkeeper_has_his_saves_and_the_goals_he_kept_out_beyond_the_shots_faced()
    {
        var groups = Map(Goalkeeper).StatGroups!;
        var goalkeeping = groups[PlayerStatGroup.Goalkeeping];

        Assert.Equal(64, goalkeeping["Saves"]);
        Assert.Equal(25, goalkeeping["SavesHeld"]);
        Assert.Equal(29, goalkeeping["SavesParried"]);
        Assert.Equal(10, goalkeeping["SavesTipped"]);
        Assert.Equal(70, goalkeeping["SavePercentage"]);
        Assert.Equal(86, goalkeeping["ExpectedSavePercentage"]);
        Assert.Equal(7, goalkeeping["CleanSheets"]);
        Assert.Equal(1.2, goalkeeping["ConcededPer90"], 2);

        // Below zero: he let in more than the shots were worth, and the sign is the point.
        Assert.Equal(-8.22, goalkeeping["ExpectedGoalsPrevented"], 2);
        Assert.Equal(-0.3288, goalkeeping["ExpectedGoalsPreventedPer90"], 4);

        // The game rounds its own saves per 90 to 2; 64 saves in 2250 minutes is 2.56.
        Assert.Equal(64.0 / 2250 * 90, goalkeeping["SavesPer90"], 6);
        Assert.DoesNotContain(PlayerStatGroup.Shooting, groups.Keys);
        Assert.DoesNotContain(PlayerStatGroup.Creating, groups.Keys);
    }

    [Fact]
    public void A_player_with_under_90_minutes_has_only_the_rates_worked_out_from_totals()
    {
        var groups = Map(Substitute).StatGroups!;

        // The game's own per-90 figures are all 0 for him, so nothing of theirs is left in; the totals it does keep
        // (3 fouls made, 0.09 non-penalty xG in 60 minutes) still give a rate.
        Assert.Equal(60, groups[PlayerStatGroup.Usage]["Minutes"]);
        Assert.Equal([PlayerStatGroup.Shooting, PlayerStatGroup.Defending, PlayerStatGroup.Usage], groups.Keys);
        Assert.Equal(new Dictionary<string, double> { ["FoulsPer90"] = 4.5 }, groups[PlayerStatGroup.Defending]);
        Assert.Equal(0.09 / 60 * 90, groups[PlayerStatGroup.Shooting]["NonPenaltyExpectedGoalsPer90"], 6);
    }

    [Fact]
    public void A_player_without_minutes_has_no_stat_groups()
    {
        var player = Read("""{"UniqueId":9,"Name":"Fixture","Minutes":{"PropertyValue":0,"Count":0},"InterceptionsPer90":{"PropertyValue":0,"Count":0}}""");

        Assert.Null(player.Adapt<Player>(_config).StatGroups);
    }

    [Fact]
    public void Without_a_group_asked_for_the_seasons_numbers_alone_add_none()
    {
        var player = Read("""{"UniqueId":9,"Name":"Fixture","Appearances":3,"Minutes":{"PropertyValue":270,"Count":3},"ShotsPer90":{"PropertyValue":1.5,"Count":1}}""");

        var mapped = player.Adapt<Player>(_config);

        Assert.Null(mapped.StatGroups);
        Assert.Equal(3, mapped.SeasonStats!.Appearances);
    }

    [Fact]
    public void The_response_names_groups_and_stats_in_camel_case_with_two_decimals()
    {
        var response = Map(Goalkeeper).Adapt<PlayerResponse>(_config);
        var groups = response.StatGroups!;

        Assert.Equal(2250, groups["usage"]["minutes"]);
        Assert.Equal(-0.33, groups["goalkeeping"]["expectedGoalsPreventedPer90"]);
        Assert.Equal(2.56, groups["goalkeeping"]["savesPer90"]);
        Assert.Equal(86, groups["goalkeeping"]["expectedSavePercentage"]);

        Assert.Null(new Player { Id = 1, Name = "Fixture" }.Adapt<PlayerResponse>(_config).StatGroups);
    }

    [Fact]
    public void Nothing_is_read_for_no_groups_and_each_group_reads_its_inputs_once()
    {
        Assert.Empty(PlayerStatConstants.PathsFor([]));
        Assert.Empty(PlayerStatConstants.PathsFor([PlayerStatGroup.Usage]));

        var paths = PlayerStatConstants.PathsFor([PlayerStatGroup.Shooting, PlayerStatGroup.Creating, PlayerStatGroup.Shooting]).ToList();

        Assert.Equal(paths.Count, paths.Distinct().Count());
        Assert.Contains("Minutes", paths);
        Assert.Contains("Appearances", paths);
        Assert.Contains("ExpectedAssists", paths);
        Assert.Contains("NonPenaltyExpectedGoals", paths);
        Assert.Contains("FoulsAgainst", paths);
        Assert.DoesNotContain("TotalSaves", paths);
    }
}
