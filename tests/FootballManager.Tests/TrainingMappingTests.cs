using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using FootballManager.Domain.Training;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos;
using FootballManager.Infrastructure.Dtos.Training;
using FootballManager.Infrastructure.Mappings;
using Mapster;

namespace FootballManager.Tests;

public class TrainingMappingTests
{
    private readonly TypeAdapterConfig _config = new();

    public TrainingMappingTests()
    {
        new MappingConfig().Register(_config);
    }

    [Fact]
    public void A_player_reads_as_his_training_screen_shows_him()
    {
        var player = new BridgePlayerTrainingDto
        {
            Id = 250606,
            Name = "Osian Dillon",
            Position = 256,
            PositionChoice = 0,
            RoleId = 128,
            RoleName = "Ailier",
            OutOfPossessionRole = new BridgeOptionDto { PropertyValue = 50, DisplayValue = "---" },
            Focus = new BridgeOptionDto { PropertyValue = -1, DisplayValue = "---" },
            Intensity = new BridgeOptionDto { PropertyValue = 1, DisplayValue = "Intensité normale" },
            IntensityAutomatic = true,
            FocusCanEdit = true,
            FocusHumanControlled = true,
            IntensityCanEdit = true,
            Rating = 6.2000000476837158,
            FocusChoices = [Row(-1, "---"), Row(9, "Vivacité")],
            // The rest periods are a submenu under "no work", which isn't a choice of its own; holidays are left out.
            IntensityChoices =
            [
                Row(-1, "Automatique"),
                Row(1, "Intensité normale"),
                new BridgeOptionDto { RowData = new BridgeOptionDto { PropertyValue = 9, DisplayValue = "Aucun travail" }, ChildList = [Row(10, "1 jour"), Row(11, "2 jours")] },
                new BridgeOptionDto { RowData = new BridgeOptionDto { PropertyValue = 19, DisplayValue = "Envoyer en vacances" }, ChildList = [Row(20, "1 semaine")] }
            ]
        };

        var training = player.BuildAdapter(_config)
            .AddParameters(MappingConfig.RoleKeysParameter, new Dictionary<ulong, string> { [128] = "Winger" })
            .AdaptToType<PlayerTraining>();

        Assert.Equal("MR", training.Position);
        Assert.Equal("Winger", training.RoleKey);
        Assert.True(training.FollowsMatchRole);
        Assert.Null(training.OutOfPossessionRole);
        Assert.Null(training.Focus);
        Assert.Equal(1, training.Intensity!.Id);
        Assert.True(training.IntensityIsAutomatic);
        Assert.True(training.CanEditFocus);
        Assert.True(training.CanEditIntensity);
        Assert.Equal(6.2, training.Rating);
        Assert.Equal([-1L, 9L], training.FocusChoices);
        Assert.Equal([-1L, 1L, 10L, 11L], training.IntensityChoices);
    }

    // The out-of-possession part of a training squad read, as the game answered it (Fixtures/Training/oop-roles.json: a
    // goalkeeper and a centre-back): the roles come in groups after the unset row, with ids of their own.
    [Fact]
    public void The_out_of_possession_roles_read_as_the_game_answered_them()
    {
        MapsterSetup.Ensure();
        var items = JsonDocument.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(SourcePath())!, "Fixtures", "Training", "oop-roles.json"), Encoding.UTF8))
            .RootElement.GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("values").Deserialize<BridgePlayerTrainingDto>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!)
            .ToList();

        var keeper = items[0].Adapt<PlayerTraining>(_config);
        var defender = items[1].Adapt<PlayerTraining>(_config);

        Assert.Equal(-31, keeper.OutOfPossessionRoleId);
        Assert.Equal(-28, defender.OutOfPossessionRoleId);
        Assert.Equal("Defesa Central", defender.OutOfPossessionRole);
        Assert.True(keeper.CanEditOutOfPossessionRole);
        Assert.Contains(50, keeper.OutOfPossessionRoleChoices);
        Assert.Contains(-27, defender.OutOfPossessionRoleChoices);
        Assert.DoesNotContain(-27, keeper.OutOfPossessionRoleChoices);
        Assert.Equal(defender.OutOfPossessionRoleChoices.Distinct().Count(), defender.OutOfPossessionRoleChoices.Count);
    }

    // The game's own position dropdown sends the player's TrainingPosition record as it is, with the picked entry in
    // NewPositionAndRoleRow (Fixtures/Training/position-changed-event.json, recorded from the game's screen).
    [Fact]
    public void The_position_write_sends_the_record_the_game_recorded()
    {
        var recorded = JsonDocument.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(SourcePath())!, "Fixtures", "Training", "position-changed-event.json"), Encoding.UTF8))
            .RootElement.GetProperty("Data");
        var fields = recorded.EnumerateObject().Select(field => field.Name).Where(name => name != "PossibleTrainingPositions").Order().ToList();

        Assert.Equal(fields, TrainingConstants.PositionFields.Append(TrainingConstants.PositionRowField).Order().ToList());
        var entry = recorded.GetProperty(TrainingConstants.PositionRowField);
        Assert.Equal("Defesa Central", entry.GetProperty("DisplayValue").GetString());
        Assert.Equal(2, entry.GetProperty("PropertyValue").GetProperty("PropertyValue").GetInt64());
    }

    [Fact]
    public void The_position_dropdown_reads_as_the_game_answered_it()
    {
        var list = JsonSerializer.Deserialize<BridgePositionListDto>(
            File.ReadAllText(Path.Combine(Path.GetDirectoryName(SourcePath())!, "Fixtures", "Training", "position-list.json"), Encoding.UTF8),
            new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

        var rows = list.Rows!;
        Assert.Equal(0UL, rows[0].RowData!.PropertyValue);
        Assert.Null(rows[0].ChildList);
        Assert.Equal(4UL, rows[1].RowData!.PropertyValue);
        Assert.Equal(5, rows[1].ChildList!.Count);
        Assert.Equal(4503599627370496UL, rows[1].ChildList![3].PropertyValue!.PropertyValue);
        Assert.Equal(16UL, rows[2].RowData!.PropertyValue);
        Assert.Equal(2UL, rows[2].ChildList![0].PropertyValue!.PropertyValue);
    }

    [Fact]
    public void An_unset_role_is_id_50_and_has_no_name()
    {
        var player = new BridgePlayerTrainingDto { OutOfPossessionRole = Row(50, "---").RowData, OutOfPossessionCanEdit = true, OutOfPossessionHumanControlled = false };

        var training = player.Adapt<PlayerTraining>(_config);

        Assert.Null(training.OutOfPossessionRole);
        Assert.Equal(50, training.OutOfPossessionRoleId);
        Assert.False(training.CanEditOutOfPossessionRole);
    }

    [Fact]
    public void A_submenu_row_carries_its_submenu_label()
    {
        var rows = TrainingRows.Of(
            [new BridgeOptionDto { RowData = new BridgeOptionDto { PropertyValue = 9, DisplayValue = "Aucun travail" }, ChildList = [Row(12, "3 jours")] }]);

        Assert.Equal("Aucun travail (3 jours)", Assert.Single(rows).DisplayValue);
    }

    [Fact]
    public void A_match_day_keeps_its_sessions_and_the_venue()
    {
        var day = new BridgeTrainingDayDto
        {
            Date = "2026-10-10",
            Events =
            [
                new BridgeCalendarEventDto { CalendarEvent = 1000, SessionIndex = 0, SessionType = 402, SessionName = "En déplacement", SessionCategory = 4, CanEdit = false },
                new BridgeCalendarEventDto { CalendarEvent = 1001, MatchVenue = "Extérieur" }
            ]
        };

        var training = day.Adapt<TrainingDay>(_config);

        var session = Assert.Single(training.Sessions);
        Assert.Equal(402, session.Type);
        Assert.False(session.CanEdit);
        Assert.Equal("Extérieur", training.Match);
    }

    private static string SourcePath([CallerFilePath] string path = "") => path;

    private static BridgeOptionDto Row(long id, string name)
    {
        return new BridgeOptionDto { RowData = new BridgeOptionDto { PropertyValue = id, DisplayValue = name } };
    }
}
