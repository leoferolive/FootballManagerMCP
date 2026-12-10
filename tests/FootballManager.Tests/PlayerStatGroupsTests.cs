using System.Net;
using System.Text;
using System.Text.Json;
using FootballManager.Api.Responses.Players;
using FootballManager.Application.Services;
using FootballManager.Domain.Players;
using FootballManager.Infrastructure.Clients;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos.Players;
using FootballManager.Infrastructure.Mappings;
using Mapster;
using McpServer.Tools;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FootballManager.Tests;

// The stat groups a player's season is read in. The fixtures are the plugin's own answers for three players of an FM27
// 27.1.1 save in Portuguese (Portugal), asked for every group's paths with the user's team as context, as the squad
// read does: a left back, a goalkeeper (Lauro, who really has 0 pressures) and a substitute with 60 minutes (for
// whom the game's own per-90 figures are all 0).
public class PlayerStatGroupsTests
{
    internal const string LeftBack = """
        {"Name":"Dorian Mela","PassAttempts":{"PropertyValue":1468,"Count":32},"PassCompleted":{"PropertyValue":1301,"Count":32},"PenaltiesTaken":{"PropertyValue":0,"Count":32},"PenaltiesScored":{"PropertyValue":0,"Count":32},"GoalsOutsideBox":{"PropertyValue":1,"Count":32},"GoalsFromDfks":{"PropertyValue":0,"Count":32},"FreeKickShots":{"PropertyValue":2,"Count":32},"ShotAttempts":{"PropertyValue":44,"Count":32},"OpenPlayCrossesAttempted":{"PropertyValue":209,"Count":32},"OpenPlayCrossesCompleted":{"PropertyValue":56,"Count":32},"TackleAttempts":{"PropertyValue":39,"Count":32},"YellowCards":{"PropertyValue":4,"Count":32},"RedCards":{"PropertyValue":0,"Count":32},"Offsides":{"PropertyValue":3,"Count":32},"StartingAppearances":{"PropertyValue":27,"Count":1},"SubAppearances":{"PropertyValue":5,"Count":1},"ManOfMatch":{"PropertyValue":2,"Count":32},"OverallAverageRating":{"PropertyValue":7.1,"Count":32},"Height":178,"PenaltiesFaced":{"PropertyValue":0,"Count":32},"PenaltiesSaved":{"PropertyValue":0,"Count":32},"Appearances":32,"Assists":11,"Blocks":{"PropertyValue":12,"Count":32},"ChancesCreated":{"PropertyValue":24,"Count":32},"CleanSheets":{"PropertyValue":0,"Count":0},"Clearances":{"PropertyValue":23,"Count":32},"Conceded":{"PropertyValue":0,"Count":0},"CrossAttempts":{"PropertyValue":245,"Count":32},"CrossesCompleted":{"PropertyValue":60,"Count":32},"DistanceRan":{"PropertyValue":312,"Count":32},"DribblesMade":{"PropertyValue":76,"Count":32},"ExpectedAssists":{"PropertyValue":9.45,"Count":32},"ExpectedGoals":{"PropertyValue":4.3,"Count":32},"ExpectedGoalsPrevented":{"PropertyValue":0,"Count":0},"FoulsAgainst":{"PropertyValue":22,"Count":32},"FoulsMade":{"PropertyValue":21,"Count":32},"GoalMistakes":{"PropertyValue":1,"Count":32},"Goals":6,"HeaderAttempts":{"PropertyValue":71,"Count":32},"HeaderCompleted":{"PropertyValue":45,"Count":32},"HeaderCompletionPercentage":{"PropertyValue":63,"Count":32},"Interceptions":{"PropertyValue":95,"Count":32},"KeyHeaders":{"PropertyValue":6,"Count":32},"KeyTackles":{"PropertyValue":1,"Count":32},"Minutes":{"PropertyValue":2098,"Count":32},"NonPenaltyExpectedGoals":{"PropertyValue":4.3,"Count":32},"OpenPlayCrossCompletionPercentage":{"PropertyValue":27,"Count":32},"KeyPasses":{"PropertyValue":90,"Count":32},"OpenPlayKeyPasses":{"PropertyValue":81,"Count":32},"PossessionLost":{"PropertyValue":362,"Count":32},"PossessionWon":{"PropertyValue":250,"Count":32},"PressuresAttempted":{"PropertyValue":181,"Count":32},"PressuresCompleted":{"PropertyValue":54,"Count":32},"ProgressivePasses":{"PropertyValue":232,"Count":32},"SavesHeld":{"PropertyValue":0,"Count":0},"SavesParried":{"PropertyValue":0,"Count":0},"SavesTipped":{"PropertyValue":0,"Count":0},"ShotsBlockedDefending":{"PropertyValue":8,"Count":32},"ShotsOnTarget":{"PropertyValue":23,"Count":32},"ShotsOutsideBoxPer90":{"PropertyValue":0.686367969494757,"Count":32},"ShotsPer90":{"PropertyValue":1.9304099142040039,"Count":1},"SprintsPer90":{"PropertyValue":23.55100095328885,"Count":32},"TackleCompleted":{"PropertyValue":31,"Count":32},"TackleCompletionPercentage":{"PropertyValue":79,"Count":32},"TotalExpectedSavePercentage":{"PropertyValue":0,"Count":0},"TotalSavePercentage":{"PropertyValue":0,"Count":0},"TotalSaves":{"PropertyValue":0,"Count":0}}
        """;

    internal const string Goalkeeper = """
        {"Name":"Lauro","PassAttempts":{"PropertyValue":551,"Count":15},"PassCompleted":{"PropertyValue":512,"Count":15},"PenaltiesTaken":{"PropertyValue":0,"Count":15},"PenaltiesScored":{"PropertyValue":0,"Count":15},"GoalsOutsideBox":{"PropertyValue":0,"Count":15},"GoalsFromDfks":{"PropertyValue":0,"Count":15},"FreeKickShots":{"PropertyValue":0,"Count":15},"ShotAttempts":{"PropertyValue":0,"Count":15},"OpenPlayCrossesAttempted":{"PropertyValue":0,"Count":15},"OpenPlayCrossesCompleted":{"PropertyValue":0,"Count":15},"TackleAttempts":{"PropertyValue":1,"Count":15},"YellowCards":{"PropertyValue":1,"Count":15},"RedCards":{"PropertyValue":0,"Count":15},"Offsides":{"PropertyValue":0,"Count":15},"StartingAppearances":{"PropertyValue":15,"Count":1},"SubAppearances":{"PropertyValue":0,"Count":1},"ManOfMatch":{"PropertyValue":0,"Count":15},"OverallAverageRating":{"PropertyValue":6.8,"Count":15},"Height":188,"PenaltiesFaced":{"PropertyValue":2,"Count":15},"PenaltiesSaved":{"PropertyValue":1,"Count":15},"Appearances":15,"Assists":0,"Blocks":{"PropertyValue":0,"Count":0},"ChancesCreated":{"PropertyValue":0,"Count":15},"CleanSheets":{"PropertyValue":6,"Count":15},"Clearances":{"PropertyValue":0,"Count":0},"Conceded":{"PropertyValue":13,"Count":15},"CrossAttempts":{"PropertyValue":0,"Count":0},"CrossesCompleted":{"PropertyValue":0,"Count":0},"DistanceRan":{"PropertyValue":87.19999694824219,"Count":15},"DribblesMade":{"PropertyValue":0,"Count":15},"ExpectedAssists":{"PropertyValue":0,"Count":15},"ExpectedGoals":{"PropertyValue":0,"Count":15},"ExpectedGoalsPrevented":{"PropertyValue":-0.22,"Count":15},"FoulsAgainst":{"PropertyValue":0,"Count":15},"FoulsMade":{"PropertyValue":0,"Count":15},"GoalMistakes":{"PropertyValue":0,"Count":15},"Goals":0,"HeaderAttempts":{"PropertyValue":0,"Count":0},"HeaderCompleted":{"PropertyValue":0,"Count":0},"HeaderCompletionPercentage":{"PropertyValue":0,"Count":0},"Interceptions":{"PropertyValue":10,"Count":15},"KeyHeaders":{"PropertyValue":0,"Count":15},"KeyTackles":{"PropertyValue":0,"Count":15},"Minutes":{"PropertyValue":1350,"Count":15},"NonPenaltyExpectedGoals":{"PropertyValue":0,"Count":15},"OpenPlayCrossCompletionPercentage":{"PropertyValue":0,"Count":0},"OpenPlayKeyPasses":{"PropertyValue":0,"Count":15},"PossessionLost":{"PropertyValue":21,"Count":15},"PossessionWon":{"PropertyValue":133,"Count":15},"PressuresAttempted":{"PropertyValue":0,"Count":15},"PressuresCompleted":{"PropertyValue":0,"Count":15},"ProgressivePasses":{"PropertyValue":4,"Count":15},"SavesHeld":{"PropertyValue":20,"Count":15},"SavesParried":{"PropertyValue":8,"Count":15},"SavesTipped":{"PropertyValue":8,"Count":15},"ShotsBlockedDefending":{"PropertyValue":0,"Count":0},"ShotsOnTarget":{"PropertyValue":0,"Count":0},"ShotsOutsideBoxPer90":{"PropertyValue":0,"Count":0},"ShotsPer90":{"PropertyValue":0,"Count":0},"SprintsPer90":{"PropertyValue":0.13333333333333333,"Count":15},"TackleCompleted":{"PropertyValue":0,"Count":15},"TackleCompletionPercentage":{"PropertyValue":0,"Count":15},"TotalExpectedSavePercentage":{"PropertyValue":85,"Count":15},"TotalSavePercentage":{"PropertyValue":76,"Count":15},"TotalSaves":{"PropertyValue":36,"Count":15}}
        """;

    internal const string Reserve = """
        {"Name":"Bento","PassAttempts":{"PropertyValue":31,"Count":1},"PassCompleted":{"PropertyValue":26,"Count":1},"PenaltiesTaken":{"PropertyValue":0,"Count":1},"PenaltiesScored":{"PropertyValue":0,"Count":1},"GoalsOutsideBox":{"PropertyValue":0,"Count":1},"GoalsFromDfks":{"PropertyValue":0,"Count":1},"FreeKickShots":{"PropertyValue":0,"Count":1},"ShotAttempts":{"PropertyValue":4,"Count":1},"OpenPlayCrossesAttempted":{"PropertyValue":8,"Count":1},"OpenPlayCrossesCompleted":{"PropertyValue":0,"Count":1},"TackleAttempts":{"PropertyValue":0,"Count":1},"YellowCards":{"PropertyValue":0,"Count":1},"RedCards":{"PropertyValue":0,"Count":1},"Offsides":{"PropertyValue":1,"Count":1},"StartingAppearances":{"PropertyValue":0,"Count":1},"SubAppearances":{"PropertyValue":1,"Count":1},"ManOfMatch":{"PropertyValue":0,"Count":1},"OverallAverageRating":{"PropertyValue":6.4,"Count":1},"Height":181,"PenaltiesFaced":{"PropertyValue":0,"Count":1},"PenaltiesSaved":{"PropertyValue":0,"Count":1},"Appearances":1,"Assists":0,"Blocks":{"PropertyValue":1,"Count":1},"ChancesCreated":{"PropertyValue":0,"Count":1},"CleanSheets":{"PropertyValue":0,"Count":0},"Clearances":{"PropertyValue":0,"Count":1},"Conceded":{"PropertyValue":0,"Count":0},"CrossAttempts":{"PropertyValue":8,"Count":1},"CrossesCompleted":{"PropertyValue":0,"Count":1},"DistanceRan":{"PropertyValue":7.300000190734863,"Count":1},"DribblesMade":{"PropertyValue":1,"Count":1},"ExpectedAssists":{"PropertyValue":0,"Count":1},"ExpectedGoals":{"PropertyValue":0.09,"Count":1},"ExpectedGoalsPrevented":{"PropertyValue":0,"Count":0},"FoulsAgainst":{"PropertyValue":0,"Count":1},"FoulsMade":{"PropertyValue":3,"Count":1},"GoalMistakes":{"PropertyValue":0,"Count":1},"Goals":0,"HeaderAttempts":{"PropertyValue":1,"Count":1},"HeaderCompleted":{"PropertyValue":0,"Count":1},"HeaderCompletionPercentage":{"PropertyValue":0,"Count":1},"Interceptions":{"PropertyValue":0,"Count":1},"KeyHeaders":{"PropertyValue":0,"Count":1},"KeyTackles":{"PropertyValue":0,"Count":1},"Minutes":{"PropertyValue":60,"Count":1},"NonPenaltyExpectedGoals":{"PropertyValue":0.09,"Count":1},"OpenPlayCrossCompletionPercentage":{"PropertyValue":0,"Count":1},"OpenPlayKeyPasses":{"PropertyValue":0,"Count":1},"PossessionLost":{"PropertyValue":14,"Count":1},"PossessionWon":{"PropertyValue":0,"Count":1},"PressuresAttempted":{"PropertyValue":3,"Count":1},"PressuresCompleted":{"PropertyValue":1,"Count":1},"ProgressivePasses":{"PropertyValue":4,"Count":1},"SavesHeld":{"PropertyValue":0,"Count":0},"SavesParried":{"PropertyValue":0,"Count":0},"SavesTipped":{"PropertyValue":0,"Count":0},"ShotsBlockedDefending":{"PropertyValue":0,"Count":1},"ShotsOnTarget":{"PropertyValue":2,"Count":1},"ShotsOutsideBoxPer90":{"PropertyValue":0,"Count":0},"ShotsPer90":{"PropertyValue":0,"Count":0},"SprintsPer90":{"PropertyValue":0,"Count":0},"TackleCompleted":{"PropertyValue":0,"Count":0},"TackleCompletionPercentage":{"PropertyValue":0,"Count":0},"TotalExpectedSavePercentage":{"PropertyValue":0,"Count":0},"TotalSavePercentage":{"PropertyValue":0,"Count":0},"TotalSaves":{"PropertyValue":0,"Count":0}}
        """;

    // Abel, the other goalkeeper: his Clearances total is 0 while the game's ClearancesPer90 is 0.52 (the paths below
    // are the ones his defending group and its tracking check read).
    private const string SecondGoalkeeper = """
        {"Name":"Abel","Appearances":25,"Minutes":{"PropertyValue":2250,"Count":25},"DistanceRan":{"PropertyValue":163.60000610351562,"Count":25},"PossessionLost":{"PropertyValue":10,"Count":25},"Clearances":{"PropertyValue":0,"Count":25},"ClearancesPer90":{"PropertyValue":0.52,"Count":1},"TotalSaves":{"PropertyValue":64,"Count":25},"Conceded":{"PropertyValue":30,"Count":25}}
        """;

    private static readonly PlayerStatGroup[] AllGroups = Enum.GetValues<PlayerStatGroup>();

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

    private PlayerSeasonDetail Detail(string json, params PlayerStatGroup[] groups)
    {
        return Read(json).BuildAdapter(_config)
            .AddParameters(MappingConfig.StatGroupsParameter, (IReadOnlyCollection<PlayerStatGroup>)(groups.Length == 0 ? AllGroups : groups))
            .AdaptToType<Player>().StatGroups!;
    }

    // The same player with other minutes, as the game would have him at that point of the season.
    private static string WithMinutes(string json, int minutes)
    {
        var node = System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();
        node["Minutes"] = new System.Text.Json.Nodes.JsonObject { ["PropertyValue"] = minutes, ["Count"] = 3 };
        return node.ToJsonString();
    }

    private static string Without(string json, params string[] names)
    {
        var node = System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();

        foreach (var name in names)
        {
            node[name] = 0;
        }

        return node.ToJsonString();
    }

    [Fact]
    public void An_outfield_player_has_each_group_with_the_minutes_behind_it()
    {
        var detail = Detail(LeftBack);

        Assert.Equal(2098, detail.Usage.Minutes);
        Assert.Equal(32, detail.Usage.Appearances);
        Assert.True(detail.Usage.Detailed);
        Assert.Equal(312.0 / 2098 * 90, detail.Usage.DistanceKmPer90!.Value, 6);
        Assert.Equal(
            [PlayerStatGroup.Shooting, PlayerStatGroup.Creating, PlayerStatGroup.Passing, PlayerStatGroup.Defending,
             PlayerStatGroup.Pressing, PlayerStatGroup.Aerial, PlayerStatGroup.Physical, PlayerStatGroup.Discipline],
            detail.Groups.Keys);
        Assert.DoesNotContain(PlayerStatGroup.Goalkeeping, detail.Groups.Keys);
    }

    [Fact]
    public void Rates_come_from_the_games_totals_and_the_minutes_and_match_the_games_own_per_90()
    {
        var groups = Detail(LeftBack).Groups;

        // 54 of 181 pressures, 250 won and 362 lost possessions, 232 progressive passes, 31 tackles, 45 headers.
        Assert.Equal(181.0 / 2098 * 90, groups[PlayerStatGroup.Pressing]["PressuresAttemptedPer90"], 9);
        Assert.Equal(54.0 / 181 * 100, groups[PlayerStatGroup.Pressing]["PressureSuccessPercentage"], 9);
        Assert.Equal(362.0 / 2098 * 90, groups[PlayerStatGroup.Defending]["PossessionLostPer90"], 9);
        Assert.Equal(21.0 / 2098 * 90, groups[PlayerStatGroup.Defending]["FoulsPer90"], 9);
        Assert.Equal(232.0 / 2098 * 90, groups[PlayerStatGroup.Passing]["ProgressivePassesPer90"], 9);
        Assert.Equal(312.0 / 2098 * 90, groups[PlayerStatGroup.Physical]["DistanceRanPer90"], 9);
        Assert.Equal(22.0 / 2098 * 90, groups[PlayerStatGroup.Creating]["FoulsAgainstPer90"], 9);
        Assert.Equal(9.45 / 2098 * 90, groups[PlayerStatGroup.Creating]["ExpectedAssistsPer90"], 9);
        Assert.Equal(90.0 / 2098 * 90, groups[PlayerStatGroup.Creating]["KeyPassesPer90"], 9);
        Assert.Equal(81.0 / 2098 * 90, groups[PlayerStatGroup.Creating]["OpenPlayKeyPassesPer90"], 9);
        Assert.Equal(24.0 / 2098 * 90, groups[PlayerStatGroup.Creating]["ChancesCreatedPer90"], 9);
        Assert.Equal((4.3 + 9.45) / 2098 * 90, groups[PlayerStatGroup.Shooting]["NonPenaltyExpectedGoalsPlusExpectedAssistsPer90"], 9);

        // What the game keeps as a per-90 alone is read as it is, and so are its percentages (0-100).
        Assert.Equal(1.9304099, groups[PlayerStatGroup.Shooting]["ShotsPer90"], 6);
        Assert.Equal(79, groups[PlayerStatGroup.Defending]["TackleCompletionPercentage"]);
        Assert.Equal(63, groups[PlayerStatGroup.Aerial]["HeaderCompletionPercentage"]);

        // For a player with the minutes, the game's own figures say the same.
        Assert.Equal(1.33, groups[PlayerStatGroup.Defending]["TacklesCompletedPer90"], 2);
        Assert.Equal(10.72, groups[PlayerStatGroup.Defending]["PossessionWonPer90"], 2);
    }

    [Fact]
    public void Passes_crosses_penalties_cards_and_the_other_reads_come_from_the_totals_and_the_minutes()
    {
        var groups = Detail(LeftBack).Groups;
        var usage = Detail(LeftBack).Usage;

        Assert.Equal(1468, groups[PlayerStatGroup.Passing]["PassesAttempted"]);
        Assert.Equal(1301, groups[PlayerStatGroup.Passing]["PassesCompleted"]);
        Assert.Equal(1468.0 / 2098 * 90, groups[PlayerStatGroup.Passing]["PassesAttemptedPer90"], 9);
        Assert.Equal(1301.0 / 2098 * 90, groups[PlayerStatGroup.Passing]["PassesCompletedPer90"], 9);

        // The share is worked out from the totals, not the game's rounded whole number.
        Assert.Equal(1301.0 / 1468 * 100, groups[PlayerStatGroup.Passing]["PassCompletionPercentage"], 9);
        Assert.Equal(209.0 / 2098 * 90, groups[PlayerStatGroup.Creating]["OpenPlayCrossesAttemptedPer90"], 9);
        Assert.Equal(56, groups[PlayerStatGroup.Creating]["OpenPlayCrossesCompleted"]);
        Assert.Equal(39.0 / 2098 * 90, groups[PlayerStatGroup.Defending]["TacklesAttemptedPer90"], 9);
        // 23 of 44 shots on target, worked out from the totals (the game only has the rounded 52).
        Assert.Equal(23.0 / 44 * 100, groups[PlayerStatGroup.Shooting]["ShotsOnTargetPercentage"], 9);
        Assert.Equal(44, groups[PlayerStatGroup.Shooting]["ShotAttempts"]);
        Assert.Equal(1, groups[PlayerStatGroup.Shooting]["GoalsOutsideBox"]);
        Assert.Equal(2, groups[PlayerStatGroup.Shooting]["FreeKickShots"]);
        Assert.Equal(0, groups[PlayerStatGroup.Shooting]["PenaltiesTaken"]);
        Assert.Equal(4, groups[PlayerStatGroup.Discipline]["YellowCards"]);
        Assert.Equal(4.0 / 2098 * 90, groups[PlayerStatGroup.Discipline]["YellowCardsPer90"], 9);
        Assert.Equal(3, groups[PlayerStatGroup.Discipline]["Offsides"]);

        Assert.Equal(27, usage.StartingAppearances);
        Assert.Equal(5, usage.SubAppearances);
        Assert.Equal(2, usage.PlayerOfTheMatchAwards);
        Assert.Equal(7.1, usage.AverageRating!.Value, 9);
        Assert.Equal(178, usage.HeightCm);
    }

    [Fact]
    public void A_player_who_never_shot_has_no_shots_on_target_percentage_instead_of_a_zero()
    {
        var node = System.Text.Json.Nodes.JsonNode.Parse(LeftBack)!.AsObject();
        node["ShotAttempts"] = new System.Text.Json.Nodes.JsonObject { ["PropertyValue"] = 0, ["Count"] = 0 };

        Assert.False(Detail(node.ToJsonString()).Groups[PlayerStatGroup.Shooting].ContainsKey("ShotsOnTargetPercentage"));
        Assert.Contains("ShotAttempts", PlayerStatConstants.PathsFor([PlayerStatGroup.Shooting]));
    }

    [Fact]
    public void A_goalkeeper_has_his_penalties_faced_and_saved()
    {
        var goalkeeping = Detail(Goalkeeper).Groups[PlayerStatGroup.Goalkeeping];

        Assert.Equal(2, goalkeeping["PenaltiesFaced"]);
        Assert.Equal(1, goalkeeping["PenaltiesSaved"]);
    }

    [Fact]
    public void A_player_with_no_passes_has_no_pass_percentage_and_a_game_rating_of_zero_is_no_rating()
    {
        var node = System.Text.Json.Nodes.JsonNode.Parse(LeftBack)!.AsObject();
        node["PassAttempts"] = new System.Text.Json.Nodes.JsonObject { ["PropertyValue"] = 0, ["Count"] = 0 };
        node["OverallAverageRating"] = new System.Text.Json.Nodes.JsonObject { ["PropertyValue"] = 0, ["Count"] = 0 };

        var detail = Detail(node.ToJsonString());

        Assert.False(detail.Groups[PlayerStatGroup.Passing].ContainsKey("PassCompletionPercentage"));
        Assert.Null(detail.Usage.AverageRating);
    }

    [Fact]
    public void A_real_zero_is_a_zero_not_a_missing_number()
    {
        // Lauro the goalkeeper really made no pressure, dribble or cross in 1350 minutes.
        var groups = Detail(Goalkeeper).Groups;

        Assert.Equal(0, groups[PlayerStatGroup.Pressing]["PressuresAttemptedPer90"]);
        Assert.Equal(0, groups[PlayerStatGroup.Creating]["CrossAttemptsPer90"]);
        Assert.False(groups[PlayerStatGroup.Pressing].ContainsKey("PressureSuccessPercentage"), "no pressures, no share");
        Assert.Equal(133.0 / 1350 * 90, groups[PlayerStatGroup.Defending]["PossessionWonPer90"], 9);
    }

    // The Allan FCL sheets' per-90 columns (Cab Dec/90, saves by kind, goals from outside the box, goals without penalties): rates
    // worked out from the totals the game already answers.
    [Fact]
    public void The_totals_the_sheets_show_per_90_are_rates_worked_out_from_the_totals_and_the_minutes()
    {
        var player = Detail(LeftBack).Groups;
        var keeper = Detail(Goalkeeper).Groups[PlayerStatGroup.Goalkeeping];

        Assert.Equal(6.0 / 2098 * 90, player[PlayerStatGroup.Aerial]["KeyHeadersPer90"], 9);
        Assert.Equal(1.0 / 2098 * 90, player[PlayerStatGroup.Shooting]["GoalsOutsideBoxPer90"], 9);
        Assert.Equal(0, player[PlayerStatGroup.Shooting]["PenaltiesTakenPer90"]);
        Assert.Equal(0, player[PlayerStatGroup.Shooting]["PenaltiesScoredPer90"]);
        Assert.Equal(20.0 / 1350 * 90, keeper["SavesHeldPer90"], 9);
        Assert.Equal(8.0 / 1350 * 90, keeper["SavesParriedPer90"], 9);
        Assert.Equal(8.0 / 1350 * 90, keeper["SavesTippedPer90"], 9);

        // They rank (rates), and the totals they come from still don't.
        Assert.NotNull(PercentileMetrics.Resolve("keyHeadersPer90"));
        Assert.NotNull(PercentileMetrics.Resolve("savesHeldPer90"));
        Assert.True(PercentileMetrics.IsTotal("keyHeaders"));
    }

    [Fact]
    public void A_goalkeeper_has_his_saves_and_the_goals_he_kept_out_beyond_the_shots_faced()
    {
        var goalkeeping = Detail(Goalkeeper).Groups[PlayerStatGroup.Goalkeeping];

        Assert.Equal(36, goalkeeping["Saves"]);
        Assert.Equal(20, goalkeeping["SavesHeld"]);
        Assert.Equal(8, goalkeeping["SavesParried"]);
        Assert.Equal(8, goalkeeping["SavesTipped"]);
        Assert.Equal(76, goalkeeping["SavePercentage"]);
        Assert.Equal(85, goalkeeping["ExpectedSavePercentage"]);
        Assert.Equal(6, goalkeeping["CleanSheets"]);

        // Below zero: he let in more than the shots were worth, and the sign is the point.
        Assert.Equal(-0.22, goalkeeping["ExpectedGoalsPrevented"], 2);
        Assert.Equal(-0.22 / 1350 * 90, goalkeeping["ExpectedGoalsPreventedPer90"], 9);

        // The game truncates its own saves per 90 to 2; 36 saves in 1350 minutes is 2.4.
        Assert.Equal(2.4, goalkeeping["SavesPer90"], 9);
        Assert.Equal(13.0 / 1350 * 90, goalkeeping["ConcededPer90"], 9);
    }

    [Fact]
    public void A_goalkeepers_clearances_are_the_games_own_rate_since_its_total_is_zero_for_him()
    {
        var detail = Detail(SecondGoalkeeper, PlayerStatGroup.Defending);

        Assert.Equal(0.52, detail.Groups[PlayerStatGroup.Defending]["ClearancesPer90"], 2);
        Assert.DoesNotContain("Clearances", PlayerStatConstants.PathsFor([PlayerStatGroup.Defending]));
    }

    [Fact]
    public void An_outfield_player_has_no_goalkeeping_group_even_when_asked_for_it()
    {
        Assert.Empty(Detail(LeftBack, PlayerStatGroup.Goalkeeping).Groups);
    }

    [Fact]
    public void A_player_the_game_did_not_track_loses_the_groups_that_depend_on_tracking()
    {
        // No distance run and no possession lost in 2098 minutes: the pressing, passing, physical and defending
        // zeroes would only mean "not recorded". The events it counts without tracking stay.
        var detail = Detail(Without(LeftBack, "DistanceRan", "PossessionLost"));

        Assert.False(detail.Usage.Detailed);
        Assert.Null(detail.Usage.DistanceKmPer90);
        Assert.Equal([PlayerStatGroup.Shooting, PlayerStatGroup.Creating, PlayerStatGroup.Aerial, PlayerStatGroup.Discipline], detail.Groups.Keys);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(71, true)]
    [InlineData(72, true)]
    [InlineData(86, true)]
    [InlineData(89, true)]
    [InlineData(90, false)]
    [InlineData(91, false)]
    public void Under_90_minutes_a_player_has_his_usage_and_no_stat(int minutes, bool onlyUsage)
    {
        // The game zeroes its per-90 figures up to 71 minutes and the distance up to 89; the threshold is ours, above both.
        var detail = Detail(WithMinutes(LeftBack, minutes));

        Assert.Equal(minutes, detail.Usage.Minutes);
        Assert.Equal(onlyUsage, detail.Groups.Count == 0);
        Assert.Equal(onlyUsage, detail.Usage.Detailed is null);
        Assert.Equal(onlyUsage, detail.Usage.DistanceKmPer90 is null);

        if (!onlyUsage)
        {
            Assert.Equal(181.0 / minutes * 90, detail.Groups[PlayerStatGroup.Pressing]["PressuresAttemptedPer90"], 9);
        }
    }

    [Fact]
    public void A_substitute_the_game_gave_all_zero_rates_has_only_his_usage()
    {
        var detail = Detail(Reserve);

        Assert.Equal(60, detail.Usage.Minutes);
        Assert.Equal(1, detail.Usage.Appearances);
        Assert.Empty(detail.Groups);
    }

    [Fact]
    public void Without_a_group_asked_for_a_player_has_no_stat_groups_whatever_the_game_sent()
    {
        var mapped = Read(LeftBack).Adapt<Player>(_config);

        Assert.Null(mapped.StatGroups);
        Assert.Equal(32, mapped.SeasonStats!.Appearances);
    }

    [Fact]
    public void Only_the_groups_asked_for_are_read()
    {
        var detail = Detail(LeftBack, PlayerStatGroup.Aerial, PlayerStatGroup.Aerial);

        Assert.Equal([PlayerStatGroup.Aerial], detail.Groups.Keys);
    }

    // Pins the whole statGroups JSON (every group's names, camelCase keys, rounding, order) for the fixtures above, so the
    // names can be moved around in the code without the answer changing. After an intended change, review the diff and
    // rewrite the fixture with MCPFM_UPDATE_SNAPSHOTS=1.
    [Fact]
    public void The_full_stat_groups_json_matches_the_checked_in_snapshot()
    {
        var actual = new System.Text.Json.Nodes.JsonObject();

        foreach (var (name, json) in new[] { ("leftBack", LeftBack), ("goalkeeper", Goalkeeper), ("reserve", Reserve), ("secondGoalkeeper", SecondGoalkeeper) })
        {
            var response = Read(json).BuildAdapter(_config)
                .AddParameters(MappingConfig.StatGroupsParameter, (IReadOnlyCollection<PlayerStatGroup>)AllGroups)
                .AdaptToType<Player>().Adapt<PlayerResponse>(_config);
            actual[name] = System.Text.Json.Nodes.JsonNode.Parse(JsonSerializer.Serialize(response.StatGroups));
        }

        var text = actual.ToJsonString(new JsonSerializerOptions { WriteIndented = true }).ReplaceLineEndings("\n") + "\n";
        var path = Path.Combine(Path.GetDirectoryName(SourcePath())!, "Fixtures", "stat-groups.json");

        if (Environment.GetEnvironmentVariable("MCPFM_UPDATE_SNAPSHOTS") == "1")
        {
            File.WriteAllText(path, text);
        }

        Assert.True(File.ReadAllText(path).ReplaceLineEndings("\n") == text,
            $"statGroups JSON changed. If intended, rerun with MCPFM_UPDATE_SNAPSHOTS=1 to rewrite {path}.{Environment.NewLine}{text}");
    }

    // The Domain names every stat; the infrastructure only says where each is read from. So every name the Domain gives
    // has a mapping (or is one of the two worked out from totals), and the lower-is-better stats are names of its own.
    [Fact]
    public void Every_stat_name_of_the_domain_is_mapped_to_a_path_or_worked_out_from_totals()
    {
        var derived = new[] { PlayerStatConstants.NonPenaltyExpectedGoalsPlusExpectedAssistsPer90, PlayerStatConstants.PressureSuccessPercentage, PlayerStatConstants.PassCompletionPercentage, PlayerStatConstants.ShotsOnTargetPercentage, PlayerStatKeys.Shooting.ShotAttempts };

        foreach (var (group, names) in PlayerStatKeys.Names)
        {
            var mapped = PlayerStatConstants.Groups[group].Select(stat => stat.Name).Concat(derived.Where(d => names.Contains(d)));
            Assert.Equal(names.Order(), mapped.Order());
        }

        var all = PlayerStatKeys.Names.Values.SelectMany(names => names).Concat(PlayerStatKeys.UsageNames).ToList();
        Assert.Equal(all.Count, all.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(PlayerStatKeys.LowerIsBetter, name => Assert.Contains(name, all));
    }

    private static string SourcePath([System.Runtime.CompilerServices.CallerFilePath] string path = "")
    {
        return path;
    }

    [Fact]
    public void The_response_names_groups_and_stats_in_camel_case_with_three_decimals_and_two_for_percentages()
    {
        var response = Read(Goalkeeper).BuildAdapter(_config)
            .AddParameters(MappingConfig.StatGroupsParameter, (IReadOnlyCollection<PlayerStatGroup>)AllGroups)
            .AdaptToType<Player>().Adapt<PlayerResponse>(_config);
        var groups = response.StatGroups!;

        var usage = Assert.IsType<PlayerUsageResponse>(groups["usage"]);
        Assert.Equal(1350, usage.Minutes);
        Assert.Equal(15, usage.Appearances);
        Assert.True(usage.Detailed);
        Assert.Equal(Math.Round(87.2 / 1350 * 90, 2), usage.DistanceKmPer90);

        var goalkeeping = Assert.IsType<Dictionary<string, double>>(groups["goalkeeping"]);
        Assert.Equal(-0.015, goalkeeping["expectedGoalsPreventedPer90"]);
        Assert.Equal(2.4, goalkeeping["savesPer90"]);
        Assert.Equal(85, goalkeeping["expectedSavePercentage"]);
        Assert.Equal(Math.Round(13.0 / 1350 * 90, 3), goalkeeping["concededPer90"]);

        Assert.Null(new Player { Id = 1, Name = "Fixture" }.Adapt<PlayerResponse>(_config).StatGroups);
    }

    [Fact]
    public void The_paths_asked_for_hold_no_duplicates_and_each_group_reads_what_its_rates_need()
    {
        Assert.Empty(PlayerStatConstants.PathsFor([]));

        var paths = PlayerStatConstants.PathsFor([PlayerStatGroup.Shooting, PlayerStatGroup.Goalkeeping, PlayerStatGroup.Shooting]).ToList();

        Assert.Equal(paths.Count, paths.Distinct().Count());
        Assert.All(
            new[] { "Minutes", "Appearances", "DistanceRan", "PossessionLost", "ExpectedAssists", "NonPenaltyExpectedGoals", "TotalSaves", "Conceded" },
            path => Assert.Contains(path, paths));
        Assert.DoesNotContain("PressuresAttempted", paths);
    }

    [Theory]
    [InlineData("defending")]
    [InlineData("Defending")]
    [InlineData(" GOALKEEPING ")]
    public void Group_names_are_read_in_any_case(string name)
    {
        var result = StatGroupNames.Parse([name]);

        Assert.True(result.IsSuccess);
        Assert.Single(result.Value);
    }

    [Theory]
    [InlineData("usage")]
    [InlineData("3")]
    [InlineData("-1")]
    [InlineData("shooting,creating")]
    [InlineData("")]
    [InlineData("bogus")]
    public void Anything_but_one_of_the_eight_groups_is_refused_listing_them(string name)
    {
        var result = StatGroupNames.Parse(["shooting", name]);

        Assert.True(result.IsFailed);
        var message = Assert.Single(result.Errors.OfType<FootballManager.Application.ResultErrors.ValidationError>()).ErrorMessages.Single();
        Assert.Contains("shooting, creating, passing, defending, pressing, aerial, physical, goalkeeping", message);
    }

    [Theory]
    [InlineData("/api/v1/squad?statGroups=usage")]
    [InlineData("/api/v1/squad?statGroups=3")]
    [InlineData("/api/v1/squad?statGroups=defending&statGroups=bogus")]
    [InlineData("/api/v1/teams/Real Vilanova?statGroups=usage")]
    [InlineData("/api/v1/teams/Real Vilanova?statGroups=2")]
    public async Task The_API_answers_400_for_a_group_that_is_not_one_of_the_eight(string path)
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("shooting, creating, passing, defending, pressing, aerial, physical, goalkeeping", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task The_squad_read_asks_the_game_for_the_groups_paths_and_keeps_the_seasons_numbers_off_unless_asked()
    {
        var plugin = new FakeSquadGame(LeftBack);
        var client = SquadClient(plugin);

        var squad = await client.GetSquadAsync([], false, false, [PlayerStatGroup.Pressing], false, CancellationToken.None);

        var asked = plugin.SquadProps!;
        Assert.Contains("PressuresAttempted", asked);
        Assert.Contains("DistanceRan", asked);
        Assert.Contains("Minutes", asked);
        Assert.DoesNotContain("TotalSaves", asked);
        Assert.Equal(asked.Count, asked.Distinct().Count());

        var player = Assert.Single(squad.Players);
        Assert.Null(player.SeasonStats);
        Assert.Equal(181.0 / 2098 * 90, player.StatGroups!.Groups[PlayerStatGroup.Pressing]["PressuresAttemptedPer90"], 9);

        var withSeason = await SquadClient(new FakeSquadGame(LeftBack))
            .GetSquadAsync([], false, true, [PlayerStatGroup.Pressing], false, CancellationToken.None);
        Assert.Equal(32, withSeason.Players[0].SeasonStats!.Appearances);

        var plain = new FakeSquadGame(LeftBack);
        var none = await SquadClient(plain).GetSquadAsync([], false, false, [], false, CancellationToken.None);
        Assert.DoesNotContain("PressuresAttempted", plain.SquadProps!);
        Assert.Null(none.Players[0].StatGroups);
    }

    [Fact]
    public async Task The_MCP_tools_send_each_group_by_its_lowercase_name()
    {
        var handler = new RecordingHandler("{}");
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient("FootballManagerApi").Returns(_ => new HttpClient(handler) { BaseAddress = new Uri("http://localhost:5120") });

        await SquadTools.GetSquad(factory, statGroups: [StatGroup.Defending, StatGroup.Goalkeeping]);
        await TeamsTools.GetTeam(factory, "Atlético Serrano", [StatGroup.Pressing]);
        await TeamsTools.GetTeam(factory, "Atlético Serrano");

        Assert.Equal("statGroups=defending&statGroups=goalkeeping", Query(handler.Requests[0].Uri!, "includeStats=false"));
        Assert.Equal("statGroups=pressing", handler.Requests[1].Uri!.Query.TrimStart('?'));
        Assert.Equal(string.Empty, handler.Requests[2].Uri!.Query.TrimStart('?'));
    }

    private static string Query(Uri uri, string without)
    {
        return string.Join('&', uri.Query.TrimStart('?').Split('&').Where(part => part.StartsWith("statGroups")));
    }

    private static SquadBridgeClient SquadClient(FakeSquadGame plugin)
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(plugin) { BaseAddress = new Uri("http://localhost:5121") });
        var bridge = new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState());
        return new SquadBridgeClient(bridge, new GameVocabulary(bridge));
    }

    // The plugin with one player in the squad, keeping which paths the squad read asked for.
    private sealed class FakeSquadGame(string player) : HttpMessageHandler
    {
        public List<string>? SquadProps { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.PathAndQuery;
            string body;

            if (path.StartsWith("/squad"))
            {
                var query = System.Web.HttpUtility.ParseQueryString(request.RequestUri.Query);
                SquadProps = [.. query["props"]!.Split(',')];
                body = $$"""{"count":1,"items":[{"source":{"$ref":"Person","index":1},"values":{{player}}}]}""";
            }
            else if (path.StartsWith("/enums"))
            {
                body = "{}";
            }
            else
            {
                body = """{"values":{"TeamName":"Real Vilanova"}}""";
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }
}
