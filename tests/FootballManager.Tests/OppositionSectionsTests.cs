using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using FootballManager.Application.Services;
using FootballManager.Domain.Teams;
using FootballManager.Infrastructure.Dtos.Teams;
using FootballManager.Infrastructure.Mappings;

namespace FootballManager.Tests;

public class OppositionSectionsTests
{
    [Fact]
    public void The_game_enums_give_duty_flags_by_phase_and_roles_without_them()
    {
        var keys = Keys();

        Assert.Equal("Support", keys.Duties(inPossession: true)[4194304]);
        // Out of possession the enum names carry a prefix the key doesn't.
        Assert.Equal("Attack", keys.Duties(inPossession: false)[8388608]);
        Assert.DoesNotContain("Support", keys.Roles(inPossession: true).Values);
    }

    [Fact]
    public void A_role_mask_with_a_duty_flag_splits_into_the_roles_key_and_the_duty_key()
    {
        var keys = Keys();
        var role = keys.Roles(inPossession: true).First(pair => pair.Key < 2097152).Key;

        var (key, duty) = ExpectedRoles.Decode(role | 4194304UL, keys.Roles(true), keys.Duties(true));

        Assert.Equal(keys.Roles(true)[role], key);
        Assert.Equal("Support", duty);
    }

    [Fact]
    public void A_mask_without_a_duty_has_a_role_and_no_duty_and_an_unknown_mask_gives_nothing()
    {
        var keys = Keys();
        var role = keys.Roles(inPossession: true).First(pair => pair.Key < 2097152).Key;

        Assert.Equal((keys.Roles(true)[role], (string?)null), ExpectedRoles.Decode(role, keys.Roles(true), keys.Duties(true)));
        Assert.Equal(((string?)null, (string?)null), ExpectedRoles.Decode(1UL << 62, keys.Roles(true), keys.Duties(true)));
    }

    [Fact]
    public void Instruction_ids_become_the_keys_the_game_named_and_unnamed_ids_are_left_out()
    {
        var names = new Dictionary<string, string?> { ["10"] = "PassingStyleShorter", ["11"] = null };

        var keys = ExpectedTacticsMapping.Instructions([10, 11, 12], names);

        Assert.Equal(["PassingStyleShorter"], keys);
    }

    [Fact]
    public void A_manager_without_a_name_is_no_profile_and_tendencies_keep_the_games_text()
    {
        Assert.Null(ExpectedTacticsMapping.Manager(new BridgeManagerDto()));

        var profile = ExpectedTacticsMapping.Manager(new BridgeManagerDto
        {
            Id = 4,
            Name = "Treinador",
            Personality = "Ambicioso",
            TendsTo = [new BridgeTendencyDto { DisplayString = "Usa o contra-ataque" }, new BridgeTendencyDto { DisplayString = "" }]
        })!;

        Assert.Equal("Ambicioso", profile.Personality);
        Assert.Equal(["Usa o contra-ataque"], profile.TendsTo);
        Assert.Empty(profile.TendsNotTo);
    }

    [Fact]
    public void Formations_are_ordered_by_minutes_as_numbers_and_minutes_per_chance_needs_a_chance()
    {
        var phases = FormationAnalysisMapping.Phases(new BridgeFormationPhasesDto
        {
            InPossessionFormations =
            [
                new BridgeFormationRowDto { FormationType = "A", FormationUsedMinutes = 90, ChancesCreated = 0, FormationChancesFrequency = 0 },
                new BridgeFormationRowDto { FormationType = "B", FormationUsedMinutes = 1000, FormationUsedPercentage = 61.26, ChancesCreated = 4, FormationChancesFrequency = 250 }
            ]
        });

        Assert.Equal(["B", "A"], phases.InPossession.Select(usage => usage.Formation));
        Assert.Equal(61.3, phases.InPossession[0].MinutesPercentage);
        Assert.Equal(250, phases.InPossession[0].MinutesPerChance);
        Assert.Null(phases.InPossession[1].MinutesPerChance);
        Assert.Empty(phases.OutOfPossession);
    }

    [Fact]
    public void Sections_are_named_by_the_tools_own_keys_in_any_case_and_unknown_or_numeric_names_are_refused()
    {
        var parsed = OppositionSectionNames.Parse(["expectedLineup", " FORMATIONS "]);

        Assert.Equal(OppositionSections.ExpectedLineup | OppositionSections.Formations, parsed.Value);
        Assert.True(OppositionSectionNames.Parse(["none"]).IsFailed);
        Assert.True(OppositionSectionNames.Parse(["3"]).IsFailed);
        Assert.Equal(OppositionSections.Tactics | OppositionSections.Formations, OppositionSectionNames.Parse(["tactics,formations"]).Value);
        Assert.Equal(OppositionSections.None, OppositionSectionNames.Parse(null).Value);
    }

    private static TacticKeys Keys()
    {
        var path = Path.Combine(Path.GetDirectoryName(SourcePath())!, "Fixtures", "Tactics", "enums.json");
        return TacticKeys.From(JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, JsonElement>>>(
            File.ReadAllText(path, Encoding.UTF8), new JsonSerializerOptions(JsonSerializerDefaults.Web))!);
    }

    private static string SourcePath([CallerFilePath] string path = "") => path;
}

public class GoalAnalysisMappingTests
{
    [Fact]
    public void Goal_times_get_minute_labels_in_match_order()
    {
        var pattern = GoalAnalysisMapping.Pattern(new BridgeGoalDataDto
        {
            GoalTimes = new Dictionary<string, BridgeDisplayValueDto>
            {
                ["NinetyPlusMinutes"] = new() { DisplayValue = 2 },
                ["OneToFifteenMinutes"] = new() { DisplayValue = 8 }
            }
        }, assists: null);

        Assert.Equal(["1-15", "90+"], pattern.ByMinute.Keys);
        Assert.Equal(8, pattern.ByMinute["1-15"]);
    }

    [Fact]
    public void Locations_lose_their_prefix_and_shot_types_stay_labelled_counts_not_keys()
    {
        var pattern = GoalAnalysisMapping.Pattern(
            new BridgeGoalDataDto
            {
                ShotLocationPitch = new Dictionary<string, BridgeShotLocationDto> { ["LocationSixYardBox"] = new() { SubjectStatValue = 21 } },
                ShotTypeList =
                [
                    new BridgeLabelCountDto { DisplayValue = "Cabeca", PropertyValue = 3 },
                    new BridgeLabelCountDto { DisplayValue = "Remate colocado", PropertyValue = 30 },
                    new BridgeLabelCountDto { DisplayValue = "Cabeca", PropertyValue = 1 }
                ]
            },
            new BridgeAssistDataDto { AssistLocations = new Dictionary<string, double> { ["AssistLocationOwnHalf"] = 6 } });

        Assert.Equal(21, pattern.ByShotLocation["SixYardBox"]);
        Assert.Equal(6, pattern.AssistsByLocation["OwnHalf"]);
        Assert.Equal([("Remate colocado", 30), ("Cabeca", 4)], pattern.ByShotType.Select(entry => (entry.Label, entry.Value)));
    }

    // As the game writes it in pt-PT: a placeholder in both goal analyses, a finding in each assist analysis.
    [Fact]
    public void The_placeholder_the_game_repeats_across_analyses_is_dropped_in_any_language()
    {
        const string placeholder = "Sem dados disponiveis";
        const string finding = "17 das 47 assistencias foram dadas nas imediacoes da area.";
        string[] scored = [placeholder];
        string[] assisted = [finding];
        string[] conceded = [placeholder];
        string[] assistedAgainst = ["14 das 39 assistencias sofridas vieram de passes curtos."];

        var placeholders = GoalAnalysisMapping.Placeholders(scored, assisted, conceded, assistedAgainst);
        var pattern = GoalAnalysisMapping.Pattern(
            new BridgeGoalDataDto { SummaryStrings = [.. scored], GoalTimes = new() { ["OneToFifteenMinutes"] = new() { DisplayValue = 1 } } },
            new BridgeAssistDataDto { SummaryStrings = [.. assisted], AssistLocations = new() { ["AssistLocationInsideBox"] = 17 } },
            placeholders: placeholders);

        Assert.Equal([placeholder], placeholders);
        Assert.Equal([finding], pattern.Notes);
    }

    [Fact]
    public void An_analysis_without_any_count_drops_its_summary_even_when_no_other_analysis_repeats_it()
    {
        // Only one analysis has the placeholder, so repetition can't find it; its zero counts say there is no data.
        var pattern = GoalAnalysisMapping.Pattern(
            new BridgeGoalDataDto { SummaryStrings = ["Texto qualquer do jogo sem dados"], GoalTimes = new() { ["OneToFifteenMinutes"] = new() { DisplayValue = 0 } } },
            assists: null,
            placeholders: GoalAnalysisMapping.Placeholders());

        Assert.Empty(pattern.Notes);
    }

    [Fact]
    public void A_sentence_repeated_within_one_analysis_is_no_placeholder_and_is_given_once()
    {
        string[] scored = ["24 de 57 assistencias vieram de cruzamentos.", "24 de 57 assistencias vieram de cruzamentos."];

        var placeholders = GoalAnalysisMapping.Placeholders(scored, null, null, null);
        var pattern = GoalAnalysisMapping.Pattern(
            new BridgeGoalDataDto { SummaryStrings = [.. scored], GoalTimes = new() { ["OneToFifteenMinutes"] = new() { DisplayValue = 5 } } },
            assists: null, placeholders: placeholders);

        Assert.Empty(placeholders);
        Assert.Equal(["24 de 57 assistencias vieram de cruzamentos."], pattern.Notes);
    }

    [Fact]
    public void Set_piece_findings_keep_the_graph_type_and_prefer_the_extended_text()
    {
        var notes = GoalAnalysisMapping.SetPieces(
        [
            new BridgeSetPieceGraphDto { GraphType = "Corners", ObservationData = new() { PerformanceSummary = "curto", PerformanceSummaryExtended = "longo\ncom paragrafo" } },
            new BridgeSetPieceGraphDto { GraphType = "Vazio", ObservationData = new() }
        ]);

        var note = Assert.Single(notes);
        Assert.Equal("Corners", note.Topic);
        Assert.Equal("longo com paragrafo", note.Note);
    }
}

public class UnansweredSectionTests
{
    [Theory]
    [InlineData("section expectedLineup", "TeamReportExpectedTactic")]
    [InlineData("section tactics (style)", "ExpectedTacticalStyle")]
    [InlineData("section formations", "ExpectedFormations")]
    [InlineData("section goalAnalysis", "GoalAnalysisScoring")]
    public void A_section_the_game_left_unanswered_is_reported_as_missing_not_as_empty(string what, string path)
    {
        var record = new FootballManager.Infrastructure.Dtos.BridgeRecordDto<BridgeFormationAnalysisDto> { Pending = [path] };
        var warnings = new List<string>();

        var any = FootballManager.Infrastructure.Clients.UnansweredReads.Warn(warnings, what, record);

        Assert.True(any);
        var warning = Assert.Single(warnings);
        Assert.Contains(path, warning);
        Assert.Contains(what, warning);
        Assert.Contains("missing, not empty", warning);
    }

    [Fact]
    public void A_rejected_path_counts_too_and_an_answered_record_warns_nothing()
    {
        var warnings = new List<string>();
        var rejected = new FootballManager.Infrastructure.Dtos.BridgeRecordDto<BridgeFormationAnalysisDto> { Errors = new() { ["X"] = "no" } };

        Assert.True(FootballManager.Infrastructure.Clients.UnansweredReads.Warn(warnings, "section x", rejected));
        Assert.False(FootballManager.Infrastructure.Clients.UnansweredReads.Warn(warnings, "section x", new FootballManager.Infrastructure.Dtos.BridgeRecordDto<BridgeFormationAnalysisDto>()));
        Assert.Single(warnings);
    }

    [Fact]
    public void Zero_counts_of_an_unanswered_goal_analysis_do_not_drop_the_summary()
    {
        var goals = new BridgeGoalDataDto
        {
            SummaryStrings = ["Uma nota especifica"],
            GoalTimes = new() { ["OneToFifteenMinutes"] = new() { DisplayValue = 0 } }
        };

        var answered = GoalAnalysisMapping.Pattern(goals, null, answered: true);
        var unanswered = GoalAnalysisMapping.Pattern(goals, null, answered: false);

        Assert.Empty(answered.Notes);
        Assert.Equal(["Uma nota especifica"], unanswered.Notes);
    }
}
