using System.Collections.Specialized;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Web;
using FootballManager.Application.Exceptions;
using FootballManager.Domain.Tactics;
using FootballManager.Infrastructure.Clients;
using FootballManager.Infrastructure.Dtos;
using FootballManager.Infrastructure.Dtos.Tactics;
using FootballManager.Infrastructure.Mappings;
using Mapster;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FootballManager.Tests;

/// <summary>
/// The tactics client against answers the MCPFM plugin gave (Fixtures/Tactics: GET captures from a live game, with the
/// ids and the bulky, unused parts trimmed). The user's tactic there has three slots: the third is active
/// ("4-3-3 MD Com Extremos"), the others inactive, with the game's labels in pt-PT.
/// </summary>
public class TacticsBridgeClientTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    static TacticsBridgeClientTests()
    {
        FootballManager.Api.Mappings.MapsterSetup.Ensure();
    }

    [Fact]
    public async Task The_active_tactic_comes_with_formations_style_and_team_instructions()
    {
        var tactics = await new Game().Client().GetTacticsAsync();

        Assert.Equal("Real Vilanova", tactics.TeamName);

        var active = tactics.Active!;
        Assert.Equal("4-1-2-3 MD Com Extremos", active.InPossessionFormation);
        Assert.Equal("433DMWide", active.InPossessionFormationKey);
        Assert.Equal("4-4-2 Losango Sem Extremos", active.OutOfPossessionFormation);
        Assert.Equal("442DiamondNarrow", active.OutOfPossessionFormationKey);
        Assert.Equal("Equilibrada", active.Mentality);
        Assert.Equal("Balanced", active.MentalityKey);

        // The tactic's style is custom: the game's -1 is no style to set.
        Assert.Equal("Personalizado", active.Style);
        Assert.Equal("Invalid", active.StyleKey);

        Assert.Equal("HigherTempo", active.TeamInstructions["Tempo"]);
        Assert.Equal("WhippedCrosses", active.TeamInstructions["CrossingStyle"]);
        Assert.Equal("PassingDirectnessNone", active.TeamInstructions["PassingDirectness"]);

        // Every instruction of the game's catalog (28), not just the eleven main ones.
        Assert.Equal(28, active.TeamInstructions.Count);
        Assert.Equal("StayOnFeet", active.TeamInstructions["Tackling"]);
    }

    [Fact]
    public async Task A_style_reset_the_screen_lists_under_another_name_reads_as_the_screens_option()
    {
        var game = new Game();
        game.Edit("instruction-values", values => values["items"]![26]!["values"]!["SelectedTeamInstructionOption"] = 9001);
        game.Edit("names", names => names.AsObject()["9001"] = "CrossingStyleNone");

        var active = (await game.Client().GetTacticsAsync()).Active!;

        Assert.Equal("CrossingNone", active.TeamInstructions["CrossingStyle"]);
    }

    [Fact]
    public async Task A_held_option_the_game_names_nothing_reads_as_no_instruction()
    {
        var game = new Game();
        game.Edit("instruction-values", values => values["items"]![26]!["values"]!["SelectedTeamInstructionOption"] = 9002);

        var active = (await game.Client().GetTacticsAsync()).Active!;

        Assert.Null(active.TeamInstructions["CrossingStyle"]);
    }

    [Fact]
    public async Task Team_instructions_fall_back_to_the_games_names_until_its_tactics_screen_was_opened()
    {
        var game = new Game();
        // The plugin throws while the catalog doesn't exist, which its server answers as a 500.
        game.Fail("/instructions", HttpStatusCode.InternalServerError, "The tactics screen hasn't been opened yet.");

        var instructions = (await game.Client().GetTacticsAsync()).Active!.TeamInstructions;

        // Only the eleven main ones, by the game's property names.
        Assert.Equal(11, instructions.Count);
        Assert.Equal("HigherTempo", instructions["Tempo"]);
        Assert.Equal("TeamWidthNone", instructions["TacticWidth"]);
        Assert.Equal("PressingTrapIn", instructions["PressingTrap"]);
        Assert.Contains(game.Requests, request => request.StartsWith("/names?ids=", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_game_that_is_not_answering_is_unavailable()
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(new RefusingHandler()) { BaseAddress = new Uri("http://localhost:1") });
        var bridge = new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState());
        var vocabulary = new GameVocabulary(bridge);
        var client = new TacticsBridgeClient(bridge, vocabulary, new TeamInstructionReader(bridge, vocabulary));

        await Assert.ThrowsAsync<GameUnavailableException>(() => client.GetTacticsAsync());
    }

    [Fact]
    public async Task Recommended_styles_are_the_games_three_with_their_keys_and_labels()
    {
        var tactics = await new Game().Client().GetTacticsAsync();

        Assert.Equal(
            [("TikiTaka", "Tiki-Taka"), ("VerticalTikiTaka", "Tiki-Taka Vertical"), ("Gegenpress", "Gegenpress")],
            tactics.RecommendedStyles.Select(style => (style.Key, style.Label)));
    }

    [Fact]
    public void A_recommended_style_without_a_key_is_not_listed_and_one_without_a_label_has_none()
    {
        var overview = Overview();
        overview.RecommendedStyles = [2, 99, 1];
        overview.StyleOptions = overview.StyleOptions!.Where(option => option.PropertyValue != 1).ToList();

        var styles = TacticsBridgeClient.RecommendedStyles(overview, Keys().Styles);

        Assert.Equal([("TikiTaka", "Tiki-Taka"), ("Gegenpress", null)], styles.Select(style => (style.Key, style.Label)));
    }

    [Fact]
    public void Style_options_the_game_wraps_in_row_data_are_read_and_repeated_ones_counted_once()
    {
        var overview = Overview();
        overview.RecommendedStyles = [2];
        overview.StyleOptions =
        [
            new BridgeOptionDto { RowData = new BridgeOptionDto { PropertyValue = 2, DisplayValue = "Tiki-Taka" } },
            new BridgeOptionDto { PropertyValue = 2, DisplayValue = "Another label" }
        ];

        var styles = TacticsBridgeClient.RecommendedStyles(overview, Keys().Styles);

        Assert.Equal([("TikiTaka", "Tiki-Taka")], styles.Select(style => (style.Key, style.Label)));
    }

    [Fact]
    public void Without_recommendations_or_options_there_are_no_recommended_styles()
    {
        var overview = Overview();
        overview.RecommendedStyles = null;
        overview.StyleOptions = null;

        Assert.Empty(TacticsBridgeClient.RecommendedStyles(overview, Keys().Styles));
    }

    [Fact]
    public async Task Every_valid_slot_is_read_and_the_current_one_is_active()
    {
        var slots = (await new Game().Client().GetTacticsAsync()).Slots;

        Assert.Equal([1, 2, 3], slots.Select(slot => slot.Slot));
        Assert.Equal([false, false, true], slots.Select(slot => slot.IsActive));
        Assert.Equal("4-2-3-1 Assimetrico - Ala Esquerda", slots[0].Name);
        Assert.Equal("4-3-3 MD Com Extremos - Custom", slots[2].Name);
        Assert.All(slots, slot => Assert.Equal(11, slot.Lineup.Count));
    }

    [Fact]
    public async Task A_slot_the_game_marks_invalid_is_left_out()
    {
        var game = new Game();
        game.Edit("overview", json => json["values"]!["TacticSlot2Valid"] = false);

        var slots = (await game.Client().GetTacticsAsync()).Slots;

        Assert.Equal([1, 3], slots.Select(slot => slot.Slot));
        Assert.Equal("4-2-3-1 Assimetrico - Ala Esquerda", slots[0].Name);
        Assert.Equal("4-3-3 MD Com Extremos - Custom", slots[1].Name);
    }

    [Fact]
    public async Task The_active_slots_positions_are_the_lineups_own_and_not_inferred()
    {
        var active = (await new Game().Client().GetTacticsAsync()).Slots[2];

        Assert.Equal(
            ["GK", "DR", "DCR", "DCL", "DL", "DM", "MCR", "MCL", "AML", "AMR", "ST"],
            active.Lineup.Select(position => position.Position?.Code));
        Assert.All(active.Lineup, position => Assert.False(position.PositionInferred));

        // The labels stay as the game wrote them, in its language.
        Assert.Equal("DE (Al)", active.Lineup[4].InPossession);
        Assert.Equal("MOD (AA)", active.Lineup[9].InPossession);
    }

    [Fact]
    public async Task An_inactive_slots_positions_are_decoded_from_its_labels_and_marked_inferred()
    {
        var slots = (await new Game().Client().GetTacticsAsync()).Slots;

        // 4-1-2-2-1: "MCD (MC)" is the right of two central midfielders, "MOCE (SA)" the left of two attacking ones.
        var second = slots[1].Lineup;
        Assert.Equal("MCR", second[6].Position?.Code);
        Assert.Equal("MCL", second[7].Position?.Code);
        Assert.Equal("AMCL", second[8].Position?.Code);
        Assert.Equal("AMCR", second[9].Position?.Code);
        Assert.Equal("DM", second[5].Position?.Code);

        // 4-2-3-1: "MDCD (MAA)" and "MDCE (CJR)" are the two defensive midfielders' sides.
        var first = slots[0].Lineup;
        Assert.Equal("DMR", first[5].Position?.Code);
        Assert.Equal("DML", first[7].Position?.Code);
        Assert.Equal("AMC", first[6].Position?.Code);

        var decoded = first.Concat(second).Where(position => position.Position is not null).ToList();
        Assert.Equal(20, decoded.Count);
        Assert.All(decoded, position => Assert.True(position.PositionInferred));
    }

    [Fact]
    public async Task A_label_that_cannot_be_decoded_leaves_the_position_empty_and_not_inferred()
    {
        var slots = (await new Game().Client().GetTacticsAsync()).Slots;

        // "DAE (AP)" is a wing-back no one in the active tactic plays as: its spelling can't be told from what it shows.
        foreach (var slot in slots.Take(2))
        {
            var wingBack = slot.Lineup[4];
            Assert.Equal("DAE (AP)", wingBack.InPossession);
            Assert.Null(wingBack.Position);
            Assert.False(wingBack.PositionInferred);
        }
    }

    [Fact]
    public async Task Without_an_active_slot_nothing_can_be_decoded()
    {
        // The current slot is the second, which the game marks invalid: no slot calibrates the decoder.
        var game = new Game();
        game.Edit("overview", json =>
        {
            json["values"]!["CurrentTacticSlot"] = 1;
            json["values"]!["TacticSlot2Valid"] = false;
            json["values"]!["TacticSlot3Valid"] = false;
        });

        var slots = (await game.Client().GetTacticsAsync()).Slots;

        Assert.Equal([1], slots.Select(slot => slot.Slot));
        Assert.False(slots[0].IsActive);
        Assert.All(slots[0].Lineup, position => Assert.Null(position.Position));
        Assert.All(slots[0].Lineup, position => Assert.False(position.PositionInferred));
        Assert.Equal("GR (GRC)", slots[0].Lineup[0].InPossession);
    }

    [Fact]
    public async Task A_slots_effectiveness_and_players_effectiveness_are_read()
    {
        var slots = (await new Game().Client().GetTacticsAsync()).Slots;

        Assert.Equal(new Rating(56, 56), slots[0].Effectiveness!.Overall);
        Assert.Equal(new Rating(53, 53), slots[1].Effectiveness!.Overall);
        Assert.Equal(new Rating(55, 55), slots[2].Effectiveness!.Overall);
        Assert.Equal(new Rating(41, 41), slots[0].Effectiveness!.PlayerAbility?.Overall);
        Assert.Equal(new Rating(73, 73), slots[2].Effectiveness!.PlayerBuyIn?.Overall);
        Assert.NotNull(slots[2].Effectiveness!.TacticalUnderstanding);
        Assert.Empty(slots[2].Effectiveness!.Warnings);

        // The players come in lineup order with the slot's own rating for each.
        Assert.Equal(["Lauro", "Ravel", "Nilton"], slots[0].Lineup.Take(3).Select(position => position.PlayerName));
        Assert.Equal(new Rating(57, 57), slots[0].Lineup[0].Effectiveness);
        Assert.Equal(new Rating(52, 52), slots[1].Lineup[0].Effectiveness);
        Assert.Equal(new Rating(55, 55), slots[2].Lineup[0].Effectiveness);
        Assert.Equal(2000100105, slots[2].Lineup[0].PlayerId);
    }

    // Captured on 27.2.0.2531741, where the game never sent a slot's effectiveness nor its players (#154).
    [Fact]
    public async Task A_game_that_sends_no_effectiveness_nor_players_still_gives_the_lineup_with_a_warning()
    {
        var game = new Game();
        game.Unavailable();

        var tactics = await game.Client().GetTacticsAsync();

        Assert.Equal([TacticsBridgeClient.EffectivenessUnavailable], tactics.Warnings);
        Assert.Equal(3, tactics.Slots.Count);
        Assert.All(tactics.Slots, slot => Assert.Null(slot.Effectiveness));
        Assert.All(tactics.Slots.SelectMany(slot => slot.Lineup), position => Assert.Null(position.PlayerId));
        Assert.Equal("GR (GRC)", tactics.Slots[0].Lineup[0].InPossession);
        Assert.NotNull(tactics.Active);
        Assert.Equal(11, tactics.Active.Lineup.Count);
        Assert.NotEmpty(tactics.Active.TeamInstructions);
        Assert.Contains(tactics.Active.Lineup, position => position.InPossession.Role is not null);
    }

    [Fact]
    public async Task Players_the_game_does_not_send_alone_leave_the_effectiveness_and_warn()
    {
        var game = new Game();
        game.Unavailable(effectiveness: false);

        var tactics = await game.Client().GetTacticsAsync();

        Assert.NotNull(tactics.Slots[0].Effectiveness);
        Assert.Equal([TacticsBridgeClient.EffectivenessUnavailable], tactics.Warnings);
        Assert.All(tactics.Slots.SelectMany(slot => slot.Lineup), position => Assert.Null(position.PlayerName));
    }

    [Fact]
    public async Task A_game_that_sends_everything_has_no_warnings()
    {
        Assert.Empty((await new Game().Client().GetTacticsAsync()).Warnings);
    }

    // The 27.2.0 answers carry the change since a comparison period, which the client ignores (#154).
    [Fact]
    public async Task The_27_2_0_effectiveness_with_its_recent_change_fields_is_read()
    {
        var game = new Game();
        game.Replace("effectiveness", "effectiveness-27.2.0");

        var tactics = await game.Client().GetTacticsAsync();
        var slot = tactics.Slots[0].Effectiveness!;

        Assert.NotNull(tactics.Active);
        Assert.Equal(new Rating(56, 56), slot.Overall);
        Assert.Equal(new Rating(53, 53), tactics.Slots[1].Effectiveness!.Overall);
        Assert.NotNull(slot.PlayerAbility);
        Assert.NotNull(slot.PlayerBuyIn);
        Assert.Empty(slot.Warnings);
    }

    [Fact]
    public async Task The_game_warnings_of_a_slot_are_listed()
    {
        var game = new Game();
        game.Edit("effectiveness", json =>
            json["items"]![1]!["values"]!["TacticalEffectivenessForTacticSlot.StatusFlags"]!["PlayerBelowThresholdWarning"] = true);

        var slots = (await game.Client().GetTacticsAsync()).Slots;

        Assert.Empty(slots[0].Effectiveness!.Warnings);
        Assert.Equal(["PlayerBelowThresholdWarning"], slots[1].Effectiveness!.Warnings);
    }

    [Fact]
    public async Task The_lineup_pairs_each_slot_with_its_player_and_both_phases()
    {
        var lineup = (await new Game().Client().GetTacticsAsync()).Active!.Lineup;

        Assert.Equal(Enumerable.Range(0, 11), lineup.Select(position => position.Index));
        Assert.Equal(["Lauro", "Ravel", "Nilton"], lineup.Take(3).Select(position => position.PlayerName));
        Assert.Equal(2000100105, lineup[0].PlayerId);

        var goalkeeper = lineup[0];
        Assert.Equal("GK", goalkeeper.InPossession.Position?.Code);
        Assert.Equal("GK", goalkeeper.OutOfPossession.Position?.Code);
    }

    [Fact]
    public async Task A_lineup_slots_role_comes_from_the_players_role_table_at_the_slots_position()
    {
        var lineup = (await new Game().Client().GetTacticsAsync()).Active!.Lineup;

        // Slot 6 is a right central midfielder (2098176: a side bit and MC's 1024).
        var inPossession = lineup[6].InPossession;
        Assert.Equal("MCR", inPossession.Position?.Code);
        Assert.Equal("ChannelMidfielder", inPossession.RoleKey);
        Assert.Equal("Médio Entrelinhas", inPossession.Role);
        Assert.Equal("ME", inPossession.RoleShortName);
        Assert.Equal(new Rating(15, 15), inPossession.Rating);

        // Every role the position takes is an option, with the player's rating in it.
        Assert.Equal(
            ["CentralMidfielder", "MidfieldPlaymaker", "WideCentralMidfielder", "AdvancedPlaymaker", "AttackingMidfielder", "ChannelMidfielder"],
            inPossession.RoleOptions.Select(option => option.Key));
        Assert.Equal(new Rating(16, 16), inPossession.RoleOptions[0].Rating);
        Assert.Equal("MC", inPossession.RoleOptions[0].ShortName);

        // Out of possession it's another table, with its own role keys (the OP prefix dropped).
        var outOfPossession = lineup[6].OutOfPossession;
        Assert.Equal("WideCoverCentralMidfielder", outOfPossession.RoleKey);
        Assert.Equal("MCL", outOfPossession.RoleShortName);
        Assert.Contains(outOfPossession.RoleOptions, option => option.Key == "PressingCentralMidfielder");
    }

    [Fact]
    public async Task The_role_table_is_asked_for_by_slot_with_the_position_stripped_of_its_side()
    {
        var game = new Game();

        await game.Client().GetTacticsAsync();

        // One request per lineup slot and phase: eleven slots, two phases.
        Assert.Equal(22, game.RoleTableRequests.Count);
        Assert.Contains((6, true, 1024L), game.RoleTableRequests);
        Assert.Contains((6, false, 1024L), game.RoleTableRequests);
        Assert.Contains((2, true, 16L), game.RoleTableRequests);
    }

    [Fact]
    public async Task A_role_table_the_game_leaves_empty_means_no_role_name_and_no_options()
    {
        var lineup = (await new Game().Client().GetTacticsAsync()).Active!.Lineup;

        // The game answered no roles for slot 8 (a left striker) out of possession.
        var outOfPossession = lineup[8].OutOfPossession;
        Assert.Equal("STL", outOfPossession.Position?.Code);
        Assert.Null(outOfPossession.Role);
        Assert.Null(outOfPossession.RoleShortName);
        Assert.Empty(outOfPossession.RoleOptions);

        // The slot's own role key and rating still come from its mask.
        Assert.NotNull(outOfPossession.RoleKey);
        Assert.NotNull(outOfPossession.Rating);
    }

    [Fact]
    public async Task A_slot_without_a_player_asks_for_no_role_table()
    {
        var game = new Game();
        game.Edit("lineup-in-possession", json =>
            json["items"]![6]!["values"]!["PlayerFromTeamSelectionIndex.UniqueId"] = null);

        var lineup = (await game.Client().GetTacticsAsync()).Active!.Lineup;

        Assert.Null(lineup[6].PlayerId);
        Assert.Empty(lineup[6].InPossession.RoleOptions);
        Assert.Null(lineup[6].InPossession.Role);
        Assert.DoesNotContain((6, true, 1024L), game.RoleTableRequests);

        // The same slot out of possession still has its player (the plugin answers each phase), so its table is read.
        Assert.Contains((6, false, 1024L), game.RoleTableRequests);
        Assert.Equal(21, game.RoleTableRequests.Count);
    }

    [Fact]
    public async Task A_slot_without_a_position_has_none_and_asks_for_no_role_table()
    {
        var game = new Game();
        game.Edit("lineup-in-possession", json =>
            json["items"]![2]!["values"]!.AsObject().Remove("PositionValue"));

        var lineup = (await game.Client().GetTacticsAsync()).Active!.Lineup;

        Assert.Null(lineup[2].InPossession.Position);
        Assert.Empty(lineup[2].InPossession.RoleOptions);
        Assert.DoesNotContain(game.RoleTableRequests, request => request is (2, true, _));
    }

    [Fact]
    public async Task A_role_missing_from_the_table_still_has_its_key_but_no_name()
    {
        var game = new Game();

        // The slot's role mask is one the position's table doesn't list.
        game.Edit("lineup-in-possession", json =>
            json["items"]![6]!["values"]!["RoleValue"] = 1);

        var inPossession = (await game.Client().GetTacticsAsync()).Active!.Lineup[6].InPossession;

        Assert.Null(inPossession.Role);
        Assert.Null(inPossession.RoleShortName);
        Assert.NotNull(inPossession.RoleKey);
        Assert.Equal(6, inPossession.RoleOptions.Count);
    }

    [Fact]
    public async Task A_role_without_a_rating_has_none()
    {
        var game = new Game();
        game.Edit("lineup-in-possession", json =>
            json["items"]![6]!["values"]!.AsObject().Remove("PlayerFromTeamSelectionIndex.CurrentRoleStarRange"));

        var inPossession = (await game.Client().GetTacticsAsync()).Active!.Lineup[6].InPossession;

        Assert.Null(inPossession.Rating);
        Assert.Equal("ChannelMidfielder", inPossession.RoleKey);
    }

    [Fact]
    public async Task Only_the_lineup_places_both_phases_answered_are_read()
    {
        var game = new Game();
        game.Edit("lineup-out-of-possession", json =>
        {
            var items = json["items"]!.AsArray();
            items.RemoveAt(10);
            items.RemoveAt(9);
        });

        var lineup = (await game.Client().GetTacticsAsync()).Active!.Lineup;

        Assert.Equal(Enumerable.Range(0, 9), lineup.Select(position => position.Index));
    }

    [Fact]
    public async Task The_client_only_reads()
    {
        var game = new Game();

        await game.Client().GetTacticsAsync();

        Assert.NotEmpty(game.Requests);
        Assert.All(game.Methods, method => Assert.Equal(HttpMethod.Get, method));
    }

    [Fact]
    public async Task The_role_tables_the_game_gave_no_capture_for_are_exactly_the_expected_ones()
    {
        var game = new Game();

        await game.Client().GetTacticsAsync();

        // Of the 22 tables asked, five were captured (see the fixtures' README); these 17 get the game's empty one.
        Assert.Equal(
            [
                (0, false, 1L), (1, false, 4L), (1, true, 4L), (2, false, 16L), (3, false, 16L), (3, true, 16L), (4, false, 8L),
                (4, true, 8L), (5, false, 128L), (5, true, 128L), (7, false, 1024L), (7, true, 1024L), (8, true, 4096L),
                (9, false, 8192L), (9, true, 2048L), (10, false, 16384L), (10, true, 16384L)
            ],
            game.UnmatchedRoleTables.Order());
    }

    [Fact]
    public async Task A_tactics_read_asks_the_game_for_these_and_nothing_else()
    {
        var game = new Game();

        await game.Client().GetTacticsAsync();

        Assert.Equal(
            [
                "/enums ctx=[] first=FM.UI.TacticalStyles",
                "/get root=Human base=Team.Tactic contexts=true ctx=[Boolean:true,InPossession:false,PositionMask:*,TeamSelectionIndex:*] first=PlayerFromTeamSelectionIndex.PositionalAbilitiesRoleTable",
                "/get root=Human base=Team.Tactic contexts=true ctx=[Boolean:true,InPossession:false] first=FormationName",
                "/get root=Human base=Team.Tactic contexts=true ctx=[Boolean:true,InPossession:true,PositionMask:*,TeamSelectionIndex:*] first=PlayerFromTeamSelectionIndex.PositionalAbilitiesRoleTable",
                "/get root=Human base=Team.Tactic contexts=true ctx=[Boolean:true,InPossession:true,TeamSelectionIndex:*] first=TeamSelectionIndexDropdown",
                "/get root=Human base=Team.Tactic contexts=true ctx=[Boolean:true,InPossession:true] first=FormationName",
                "/get root=Human base=Team.Tactic contexts=true ctx=[Boolean:true] first=CurrentTacticSlot",
                "/get root=Human base=Team.Tactic each=TacticIndex:0:2 contexts=true ctx=[Boolean:true,TacticalEffectivenessComparisonPeriod:0] first=TacticalEffectivenessForTacticSlot.OverallEffectiveness",
                "/get root=Human base=Team.Tactic each=TeamInstructionID:0:32 contexts=true ctx=[Boolean:true] first=SelectedTeamInstructionOption",
                "/get root=Human base=Team.Tactic each=TeamSelectionIndex:0:10 contexts=true ctx=[Boolean:true,InPossession:false] first=PlayerFromTeamSelectionIndex.UniqueId",
                "/get root=Human base=Team.Tactic each=TeamSelectionIndex:0:10 contexts=true ctx=[Boolean:true,InPossession:true] first=PlayerFromTeamSelectionIndex.UniqueId",
                "/get root=Human ctx=[] first=Team.Name",
                "/get root=Human list=Team.Players index=0 each=TacticIndex:0:2 ref=HumanTeam:Team contexts=true ctx=[] first=TacticalEffectivenessIPPositionsList",
                "/get root=Human list=Team.Tactic.TacticalEffectivenessForTacticSlot.Players contexts=true ctx=[Boolean:true,TacticIndex:0,TacticalEffectivenessComparisonPeriod:0] first=Player.UniqueId",
                "/get root=Human list=Team.Tactic.TacticalEffectivenessForTacticSlot.Players contexts=true ctx=[Boolean:true,TacticIndex:1,TacticalEffectivenessComparisonPeriod:0] first=Player.UniqueId",
                "/get root=Human list=Team.Tactic.TacticalEffectivenessForTacticSlot.Players contexts=true ctx=[Boolean:true,TacticIndex:2,TacticalEffectivenessComparisonPeriod:0] first=Player.UniqueId",
                "/instructions ctx=[] first=",
                "/squad contexts=true ctx=[] first=Name"
            ],
            game.Routes);
    }

    [Fact]
    public async Task The_bench_comes_with_the_active_tactic_in_the_places_order_with_the_squads_ids_and_names()
    {
        var active = (await new Game().Client().GetTacticsAsync()).Active!;

        Assert.False(active.NoLineupSelected);
        Assert.Equal(
            [(11, 2000000011, "Jogador Um"), (12, 2000000013, "Jogador Tres"), (13, (int?)null, (string?)null)],
            active.Bench!.Select(place => (place.Index, place.PlayerId, place.PlayerName)));
    }

    [Fact]
    public async Task A_bench_with_nobody_picked_is_an_empty_list_with_a_warning_and_no_squad_read()
    {
        var game = new Game();
        game.Bench([null, null, null]);

        var tactics = await game.Client().GetTacticsAsync();

        Assert.Empty(tactics.Active!.Bench!);
        Assert.Contains(TacticsBridgeClient.EmptyBenchWarning, tactics.Warnings);
        Assert.DoesNotContain(game.Requests, request => request.StartsWith("/squad", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_bench_place_held_by_someone_outside_the_first_team_squad_keeps_its_index_with_a_note_and_the_rest_is_named()
    {
        var game = new Game();
        game.Bench([1001, 99999, null]);

        var tactics = await game.Client().GetTacticsAsync();

        var bench = tactics.Active!.Bench!;
        Assert.Equal([11, 12, 13], bench.Select(place => place.Index));
        Assert.Equal("Jogador Um", bench[0].PlayerName);
        Assert.Null(bench[0].Note);
        Assert.Null(bench[1].PlayerId);
        Assert.Null(bench[1].PlayerName);
        Assert.Equal(TacticsBridgeClient.NotInSquadNote, bench[1].Note);
        Assert.Null(bench[2].Note);
        Assert.DoesNotContain(tactics.Warnings, warning => warning.StartsWith("bench unavailable", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_bench_place_whose_squad_row_is_unanswered_still_makes_the_whole_bench_null_with_a_warning()
    {
        var game = new Game();
        game.Edit("set-pieces-squad", json => json["items"]![0]!["values"]!.AsObject().Remove("Name"));

        var tactics = await game.Client().GetTacticsAsync();

        Assert.Null(tactics.Active!.Bench);
        Assert.Contains(tactics.Warnings, warning => warning.StartsWith("bench unavailable", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_bench_the_game_does_not_answer_is_null_with_a_warning_and_the_rest_still_comes()
    {
        var game = new Game();
        game.FailProps("TeamSelectionIndexDropdown");

        var tactics = await game.Client().GetTacticsAsync();

        Assert.Null(tactics.Active!.Bench);
        Assert.Equal(11, tactics.Active.Lineup.Count);
        Assert.Contains(tactics.Warnings, warning => warning.StartsWith("bench unavailable", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_bench_dropdown_the_game_leaves_out_is_null_with_a_warning_not_an_empty_bench()
    {
        var game = new Game();
        game.BenchUnanswered();

        var tactics = await game.Client().GetTacticsAsync();

        Assert.Null(tactics.Active!.Bench);
        Assert.DoesNotContain(TacticsBridgeClient.EmptyBenchWarning, tactics.Warnings);
        Assert.Contains(tactics.Warnings, warning => warning.StartsWith("bench unavailable", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_lineup_with_no_player_in_any_slot_says_there_is_no_selection()
    {
        var game = new Game();

        foreach (var fixture in new[] { "lineup-in-possession", "lineup-out-of-possession" })
        {
            game.Edit(fixture, json =>
            {
                foreach (var item in json["items"]!.AsArray())
                {
                    var values = item!["values"]!.AsObject();
                    values.Remove("PlayerFromTeamSelectionIndex.UniqueId");
                    values.Remove("PlayerFromTeamSelectionIndex.Name");
                }
            });
        }

        var tactics = await game.Client().GetTacticsAsync();

        Assert.True(tactics.Active!.NoLineupSelected);
        Assert.Contains(TacticsBridgeClient.NoLineupSelectedWarning, tactics.Warnings);
    }

    [Fact]
    public async Task One_inactive_slot_is_the_only_one_evaluated_and_the_active_tactic_is_left_out()
    {
        var full = (await new Game().Client().GetTacticsAsync()).Slots[1];

        var game = new Game();
        var tactics = await game.Client().GetTacticsAsync(slot: 2);

        Assert.Null(tactics.Active);
        Assert.Equal([2], tactics.Slots.Select(slot => slot.Slot));
        Assert.Equal("Real Vilanova", tactics.TeamName);

        // Read as with all three: the same effectiveness, the same players and the same decoded positions.
        var slot = tactics.Slots[0];
        Assert.Equal(full.Name, slot.Name);
        Assert.Equal(full.Effectiveness!.Overall, slot.Effectiveness!.Overall);
        Assert.Equal(full.Lineup.Select(p => (p.PlayerId, p.InPossession, p.Position?.Code, p.PositionInferred)),
            slot.Lineup.Select(p => (p.PlayerId, p.InPossession, p.Position?.Code, p.PositionInferred)));

        // Nothing of the other slots is evaluated: one slot's effectiveness and players, no role tables, no formations.
        Assert.Contains(game.Routes, route => route.Contains("each=TacticIndex:1:1", StringComparison.Ordinal));
        Assert.DoesNotContain(game.Routes, route => route.Contains("ctx=[Boolean:true,TacticIndex:0]", StringComparison.Ordinal));
        Assert.DoesNotContain(game.Routes, route => route.Contains("ctx=[Boolean:true,TacticIndex:2]", StringComparison.Ordinal));
        Assert.Empty(game.RoleTableRequests);
        Assert.DoesNotContain(game.Routes, route => route.Contains("first=FormationName", StringComparison.Ordinal));
        Assert.DoesNotContain(game.Routes, route => route.StartsWith("/instructions", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Asking_for_the_active_slot_gives_it_with_the_active_tactic()
    {
        var game = new Game();
        var tactics = await game.Client().GetTacticsAsync(slot: 3);

        Assert.Equal([3], tactics.Slots.Select(slot => slot.Slot));
        Assert.True(tactics.Slots[0].IsActive);
        Assert.Equal("433DMWide", tactics.Active!.InPossessionFormationKey);
        Assert.Equal(11, tactics.Active.Lineup.Count);
        Assert.Equal("GK", tactics.Slots[0].Lineup[0].Position?.Code);
        Assert.Contains(game.Routes, route => route.Contains("each=TacticIndex:2:2", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Asking_for_slot_one_with_slot_three_active_still_decodes_its_positions()
    {
        var full = (await new Game().Client().GetTacticsAsync()).Slots[0];

        var game = new Game();
        var slot = (await game.Client().GetTacticsAsync(slot: 1)).Slots.Single();

        Assert.Equal(
            full.Lineup.Select(p => (p.InPossession, p.Position?.Code, p.PositionInferred)),
            slot.Lineup.Select(p => (p.InPossession, p.Position?.Code, p.PositionInferred)));
        Assert.Equal("DMR", slot.Lineup[5].Position?.Code);
        Assert.Contains(game.Routes, route => route.Contains("each=TacticIndex:0:0", StringComparison.Ordinal) == false
            && route.Contains("each=TacticIndex:0:2", StringComparison.Ordinal));
    }

    [Fact]
    public async Task When_the_game_lists_the_active_slots_positions_only_after_evaluating_it_that_is_done_once_more()
    {
        var full = (await new Game().Client().GetTacticsAsync()).Slots[1];

        var game = new Game { ListsPositionsOnlyAfterEvaluation = true };
        var slot = (await game.Client().GetTacticsAsync(slot: 2)).Slots.Single();

        // Without the fallback the active slot's labels would be empty and every position null.
        Assert.Equal(full.Lineup.Select(p => p.Position?.Code), slot.Lineup.Select(p => p.Position?.Code));
        Assert.Equal("MCR", slot.Lineup[6].Position?.Code);
        Assert.Contains(game.Routes, route => route.Contains("each=TacticIndex:2:2", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_invalid_active_slot_leaves_the_asked_slot_undecoded_without_failing()
    {
        var game = new Game();
        game.Edit("overview", json => json["values"]!["TacticSlot3Valid"] = false);

        var tactics = await game.Client().GetTacticsAsync(slot: 1);

        Assert.Null(tactics.Active);
        var slot = Assert.Single(tactics.Slots);
        Assert.All(slot.Lineup, position => Assert.Null(position.Position));
        Assert.Equal("GR (GRC)", slot.Lineup[0].InPossession);
    }

    [Fact]
    public async Task A_slot_the_game_marks_invalid_comes_back_empty_when_asked_for()
    {
        var game = new Game();
        game.Edit("overview", json => json["values"]!["TacticSlot2Valid"] = false);

        var tactics = await game.Client().GetTacticsAsync(slot: 2);

        Assert.Empty(tactics.Slots);
        Assert.Null(tactics.Active);
    }

    [Fact]
    public async Task A_roles_fit_lists_each_role_with_its_players_and_key_attributes()
    {
        var game = new Game();

        var fit = await game.Client().GetRoleFitAsync(PitchPosition.MC, inPossession: true);

        Assert.Equal(PitchPosition.MC, fit.Position);
        Assert.True(fit.InPossession);

        // The squad's roles by first appearance; only the players the game rated.
        Assert.Equal(
            ["CentralMidfielder", "MidfieldPlaymaker", "WideCentralMidfielder", "AdvancedPlaymaker", "AttackingMidfielder", "ChannelMidfielder"],
            fit.Roles.Select(role => role.Key));

        var central = fit.Roles[0];
        Assert.Equal("Médio Centro", central.Role);
        Assert.Equal("MC", central.ShortName);
        Assert.Equal(["Brutão", "Kelvin", "Gilsinho"], central.Players.Select(player => player.Name));
        Assert.Equal([1900317, 1900534, 1900255], central.Players.Select(player => player.PlayerId));
        Assert.Equal([new Rating(16, 16), new Rating(16, 16), new Rating(13, 13)], central.Players.Select(player => player.Rating));
        Assert.Equal(
            ["Passe", "Desarme", "Decisões", "Primeiro Toque", "Trabalho de Equipa"],
            central.KeyAttributes);
        Assert.Equal(8, fit.Roles[3].KeyAttributes.Count);
    }

    [Fact]
    public async Task A_roles_fit_reads_the_position_and_phase_it_was_asked_and_key_attributes_by_role_for_one_player()
    {
        var game = new Game();

        await game.Client().GetRoleFitAsync(PitchPosition.MC, inPossession: true);

        var squad = Assert.Single(game.Requests, request => request.Contains("list=Team.Players&ctx=", StringComparison.Ordinal));
        Assert.Contains("ctx=PositionMask%3A1024", squad);
        Assert.Contains("ctx=InPossession%3Atrue", squad);

        // One lookup per role, all for the first rated player (the squad's seventh).
        var lookups = game.Requests.Where(request => request.Contains("KeyAttributesForRole", StringComparison.Ordinal)).ToList();
        Assert.Equal(6, lookups.Count);
        Assert.All(lookups, request => Assert.Contains("&index=6&itemAs=Person&", request));
        Assert.Equal(6, lookups.Distinct().Count());
    }

    [Fact]
    public async Task A_player_the_game_gave_no_rating_is_left_out_of_a_role()
    {
        var game = new Game();
        game.Edit("role-fit-squad", json =>
            json["items"]![9]!["values"]!["PositionalAbilitiesRoleTable"]![5]!["CurrentAbilityStars"] = null);

        var fit = await game.Client().GetRoleFitAsync(PitchPosition.MC, inPossession: true);

        var central = fit.Roles.Single(role => role.Key == "CentralMidfielder");
        Assert.Equal(["Brutão", "Kelvin"], central.Players.Select(player => player.Name));
        Assert.Equal(3, fit.Roles.Single(role => role.Key == "ChannelMidfielder").Players.Count);
    }

    [Fact]
    public async Task A_squad_without_role_ratings_has_no_roles()
    {
        var game = new Game();
        game.Edit("role-fit-squad", json =>
        {
            foreach (var player in json["items"]!.AsArray())
            {
                player!["values"]!["PositionalAbilitiesRoleTable"] = new JsonArray();
            }
        });

        var fit = await game.Client().GetRoleFitAsync(PitchPosition.MC, inPossession: false);

        Assert.Empty(fit.Roles);
        Assert.False(fit.InPossession);
        Assert.DoesNotContain(game.Requests, request => request.Contains("KeyAttributesForRole", StringComparison.Ordinal));
    }

    // SlotLineup: a slot's labels by lineup index, with the players the game puts there.

    [Fact]
    public void A_slots_lineup_labels_each_player_by_index()
    {
        var lineup = TacticsBridgeClient.SlotLineup(Positions(0), Players(0));

        Assert.Equal(Enumerable.Range(0, 11), lineup.Select(position => position.Index));
        Assert.Equal(
            ["GR (GRC)", "DD (LI)", "DCD (CC)", "DCE (CC)", "DAE (AP)", "MDCD (MAA)", "MOC (CJA)", "MDCE (CJR)", "MOD (EAI)", "MOE (AI)", "PLC (AA)"],
            lineup.Select(position => position.InPossession));
        Assert.Equal(["Lauro", "Ravel", "Nilton"], lineup.Take(3).Select(position => position.PlayerName));
        Assert.Equal(2000100105, lineup[0].PlayerId);
        Assert.Equal(new Rating(57, 57), lineup[0].Effectiveness);
        Assert.Equal("Hugo Brandt", lineup[10].PlayerName);
    }

    [Fact]
    public void A_slots_lineup_leaves_the_position_to_the_caller()
    {
        var lineup = TacticsBridgeClient.SlotLineup(Positions(1), Players(1));

        Assert.All(lineup, position => Assert.Null(position.Position));
        Assert.All(lineup, position => Assert.False(position.PositionInferred));
    }

    [Fact]
    public void The_players_own_slot_listed_twice_counts_once()
    {
        // The game's list opens with the first slot again, wrapped in RowData.
        var positions = Positions(2);
        Assert.Equal(12, positions.Positions!.Count);
        Assert.NotNull(positions.Positions[1].RowData);

        var lineup = TacticsBridgeClient.SlotLineup(positions, Players(2));

        Assert.Equal(11, lineup.Count);
        Assert.Equal("GR (GR)", lineup[0].InPossession);
        Assert.Equal("DE (Al)", lineup[4].InPossession);
    }

    [Fact]
    public void Labels_the_game_wraps_in_row_data_are_unwrapped()
    {
        var positions = Positions(0);
        var wrapped = positions.Positions!.Where(option => option.RowData is not null);
        var plain = positions.Positions!.Where(option => option.PropertyValue is > 0);
        positions.Positions = wrapped.Concat(plain).ToList();

        var lineup = TacticsBridgeClient.SlotLineup(positions, Players(0));

        Assert.Equal("GR (GRC)", lineup[0].InPossession);
        Assert.Equal("PLC (AA)", lineup[10].InPossession);
    }

    [Fact]
    public void A_slot_with_fewer_players_than_places_keeps_every_label()
    {
        var players = Players(0);
        players.Items = players.Items.Take(8).ToList();

        var lineup = TacticsBridgeClient.SlotLineup(Positions(0), players);

        Assert.Equal(11, lineup.Count);
        Assert.NotNull(lineup[7].PlayerId);
        Assert.All(lineup.Skip(8), position => Assert.Null(position.PlayerId));
        Assert.All(lineup.Skip(8), position => Assert.Null(position.PlayerName));
        Assert.All(lineup.Skip(8), position => Assert.Null(position.Effectiveness));
        Assert.Equal("MOD (EAI)", lineup[8].InPossession);
        Assert.Equal("PLC (AA)", lineup[10].InPossession);
    }

    [Fact]
    public void A_slot_with_no_players_or_labels_still_has_eleven_empty_places()
    {
        var lineup = TacticsBridgeClient.SlotLineup(new BridgeSlotPositionsDto(), new BridgeListDto<BridgeSlotPlayerDto>());

        Assert.Equal(11, lineup.Count);
        Assert.Equal(Enumerable.Range(0, 11), lineup.Select(position => position.Index));
        Assert.All(lineup, position => Assert.Null(position.InPossession));
        Assert.All(lineup, position => Assert.Null(position.PlayerId));
    }

    [Fact]
    public void A_label_the_game_gave_no_text_is_null()
    {
        var positions = Positions(0);
        positions.Positions![5] = new BridgeOptionDto { PropertyValue = 4 };

        var lineup = TacticsBridgeClient.SlotLineup(positions, Players(0));

        Assert.Null(lineup[4].InPossession);
        Assert.Equal("MDCD (MAA)", lineup[5].InPossession);
    }

    private static BridgeTacticOverviewDto Overview()
    {
        return JsonSerializer.Deserialize<BridgeRecordDto<BridgeTacticOverviewDto>>(Fixture("overview"), Web)!.Values;
    }

    private static TacticKeys Keys()
    {
        return TacticKeys.From(JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, JsonElement>>>(Fixture("enums"), Web)!);
    }

    // A slot's positions as the game lists them for a squad player, one answer per tactic index.
    private static BridgeSlotPositionsDto Positions(int slot)
    {
        return JsonSerializer.Deserialize<BridgeListDto<BridgeSlotPositionsDto>>(Fixture("slot-positions"), Web)!.Items[slot].Values;
    }

    private static BridgeListDto<BridgeSlotPlayerDto> Players(int slot)
    {
        return JsonSerializer.Deserialize<BridgeListDto<BridgeSlotPlayerDto>>(Fixture($"slot-{slot}-players"), Web)!;
    }

    [Fact]
    public async Task The_captain_and_vice_captain_are_read_from_the_team()
    {
        var game = new Game();

        var setPieces = await game.Client().GetSetPiecesAsync();

        Assert.Equal(new SetPiecePlayer(2000000001, "Fulano Capitao"), setPieces.Captain);
        Assert.Equal(new SetPiecePlayer(2000000002, "Beltrano Vice"), setPieces.ViceCaptain);
        Assert.Contains(game.Routes, route => route.StartsWith("/get root=Human base=Team contexts=true", StringComparison.Ordinal)
                                              && route.EndsWith("first=Captain.Name", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_team_the_game_names_no_captain_for_reads_as_none_with_a_warning()
    {
        var game = new Game();
        game.Edit("set-pieces-captains", answer => answer["values"] = new JsonObject());

        var setPieces = await game.Client().GetSetPiecesAsync();

        Assert.Null(setPieces.Captain);
        Assert.Null(setPieces.ViceCaptain);
        Assert.Contains(TacticsBridgeClient.CaptainsUnavailable, setPieces.Warnings);
    }

    [Fact]
    public async Task Responsibility_names_who_decides_and_whether_the_manager_controls_it()
    {
        var setPieces = await new Game().Client().GetSetPiecesAsync();

        var responsibility = setPieces.Responsibility!;
        var manager = new SetPiecePerson(2000, 2000000099, "Tecnico Teste");

        foreach (var responsible in new[] { responsibility.Takers!, responsibility.Personnel!, responsibility.Tactic! })
        {
            Assert.True(responsible.ManagerControls);
            Assert.Equal(manager, responsible.Person);
        }
    }

    [Fact]
    public async Task A_responsibility_delegated_to_a_squad_player_names_them_and_says_the_manager_does_not_control_it()
    {
        var game = new Game();
        game.Edit("set-pieces-admin", answer =>
        {
            var responsibility = answer["values"]!["SetPieceResponsibilites"]!;
            responsibility["DoesManagerControlSetPieceTakers"] = false;
            responsibility["SetPieceTakersResponsibilityPerson"]!["index"] = 1002;
        });

        var responsibility = (await game.Client().GetSetPiecesAsync()).Responsibility!;

        Assert.False(responsibility.Takers!.ManagerControls);
        Assert.Equal(new SetPiecePerson(1002, 2000000012, "Jogador Dois"), responsibility.Takers.Person);
        Assert.True(responsibility.Tactic!.ManagerControls);
    }

    [Fact]
    public async Task Penalty_takers_come_in_the_games_order_with_the_ids_and_names_of_the_squad()
    {
        var setPieces = await new Game().Client().GetSetPiecesAsync();

        Assert.Equal(
            [
                new SetPiecePerson(1003, 2000000013, "Jogador Tres"),
                new SetPiecePerson(1001, 2000000011, "Jogador Um"),
                new SetPiecePerson(1002, 2000000012, "Jogador Dois")
            ],
            setPieces.PenaltyTakers);
    }

    [Fact]
    public async Task Takers_are_listed_per_kind_of_set_piece_and_side_in_the_games_order()
    {
        var takers = (await new Game().Client().GetSetPiecesAsync()).Takers!;

        Assert.Equal([1001, 1002, 1003], takers.Corners!.LeftFoot.Select(person => person.GameIndex));
        Assert.Equal([1004, 1005, 1001], takers.Corners.RightFoot.Select(person => person.GameIndex));
        Assert.Equal(2000000014, takers.Corners.RightFoot[0].Id);
        Assert.Equal("Jogador Quatro", takers.Corners.RightFoot[0].Name);
        Assert.Equal([1002, 1001, 1003, 1005], takers.FreeKickDirect!.LeftFoot.Select(person => person.GameIndex));
        Assert.Empty(takers.FreeKickWide!.LeftFoot);
        Assert.Empty(takers.FreeKickWide.RightFoot);
        Assert.Equal([1003, 1004], takers.FreeKickLong!.LeftFoot.Select(person => person.GameIndex));
        Assert.Equal([1004, 1002], takers.FreeKickLong.RightFoot.Select(person => person.GameIndex));
    }

    [Fact]
    public async Task A_person_outside_the_squad_is_listed_by_game_index_with_a_warning_instead_of_dropped()
    {
        var setPieces = await new Game().Client().GetSetPiecesAsync();

        var throwIn = Assert.Single(setPieces.Takers!.ThrowIns!.LeftFoot);
        Assert.Equal(new SetPiecePerson(9999), throwIn);
        Assert.Equal(new SetPiecePerson(9999), Assert.Single(setPieces.Takers.ThrowIns.RightFoot));
        var warning = Assert.Single(setPieces.Warnings);
        Assert.Contains("1 person(s)", warning, StringComparison.Ordinal);
        Assert.Contains("9999", warning, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_takers_are_read_once_a_side_for_all_kinds_of_set_piece()
    {
        var game = new Game();

        await game.Client().GetSetPiecesAsync();

        // Captains, responsibility and penalties, the two sides' takers, the squad and the manager.
        Assert.Equal(6, game.Requests.Count);
        var takers = game.Requests.Where(request => request.Contains("SetPieceTakerDataForSide", StringComparison.Ordinal)).Select(Uri.UnescapeDataString).ToList();
        Assert.Equal(2, takers.Count);
        Assert.All(takers, request =>
        {
            Assert.Contains("base=Team.Tactic.SetPiece", request, StringComparison.Ordinal);
            Assert.Contains("each=SetPieceType:0:4", request, StringComparison.Ordinal);
            Assert.Contains("ctx=SetPieceScenario:1", request, StringComparison.Ordinal);
            Assert.Contains("ctx=Boolean:true", request, StringComparison.Ordinal);
        });
        Assert.Contains(takers, request => request.Contains("ctx=SetPiecePitchSide:0", StringComparison.Ordinal));
        Assert.Contains(takers, request => request.Contains("ctx=SetPiecePitchSide:1", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_part_the_game_fails_is_a_warning_and_the_rest_is_still_returned()
    {
        var game = new Game();
        game.FailProps("SetPieceResponsibilites");

        var setPieces = await game.Client().GetSetPiecesAsync();

        Assert.Null(setPieces.Responsibility);
        Assert.Null(setPieces.PenaltyTakers);
        Assert.NotNull(setPieces.Captain);
        Assert.NotNull(setPieces.Takers!.Corners);
        Assert.Contains(setPieces.Warnings, warning => warning.StartsWith("responsibility and penalty takers unavailable", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Takers_the_game_sends_for_one_side_only_are_left_out_with_a_warning()
    {
        var game = new Game();
        game.Edit("set-pieces-takers-right", answer => answer["items"] = new JsonArray());

        var setPieces = await game.Client().GetSetPiecesAsync();

        Assert.Null(setPieces.Takers);
        Assert.Contains(TacticsBridgeClient.TakersUnavailable, setPieces.Warnings);
        Assert.NotNull(setPieces.PenaltyTakers);
    }

    [Fact]
    public async Task Names_the_squad_cannot_give_leave_the_people_with_game_indexes_and_a_warning()
    {
        var game = new Game();
        game.Fail("/squad", HttpStatusCode.InternalServerError, "System.InvalidOperationException: The game didn't send 'Team.Players' in time.");

        var setPieces = await game.Client().GetSetPiecesAsync();

        Assert.Equal(1003, setPieces.PenaltyTakers![0].GameIndex);
        Assert.Null(setPieces.PenaltyTakers[0].Name);
        Assert.Contains(setPieces.Warnings, warning => warning.StartsWith("names of the takers unavailable", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_kind_of_set_piece_the_game_sends_no_list_for_is_a_warning_of_its_own()
    {
        var game = new Game();
        game.Edit("set-pieces-takers-left", answer => answer["items"]!.AsArray().RemoveAt(4));

        var setPieces = await game.Client().GetSetPiecesAsync();

        Assert.Null(setPieces.Takers!.FreeKickLong);
        Assert.NotNull(setPieces.Takers.Corners);
        Assert.Contains(setPieces.Warnings, warning => warning.StartsWith("freeKickLong takers unavailable", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_set_pieces_map_to_the_response_leaving_out_what_the_game_didnt_name()
    {
        var setPieces = await new Game().Client().GetSetPiecesAsync();

        var response = setPieces.Adapt<FootballManager.Api.Responses.Tactics.SetPiecesResponse>();
        var json = JsonSerializer.Serialize(response, new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
        });

        Assert.Equal("Jogador Quatro", response.Takers!.Corners!.RightFoot[0].Name);
        Assert.Equal(1003, response.PenaltyTakers![0].GameIndex);
        Assert.Contains("\"throwIns\":{\"leftFoot\":[{\"gameIndex\":9999}]", json, StringComparison.Ordinal);
        Assert.Contains("\"managerControls\":true", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_routines_are_read_spot_by_spot_with_who_fills_them_and_what_each_spot_offers()
    {
        var game = new Game();

        var routines = await game.Client().GetSetPieceRoutinesAsync([SetPieceKinds.Corners]);

        var corners = Assert.Single(routines);
        Assert.Equal(2, corners.Count);
        Assert.Equal(3, corners.Max);
        Assert.Equal([0, 1], corners.Routines.Select(routine => routine.Index));

        var routine = corners.Routines[0];
        Assert.Equal("Routine 1", routine.Name);
        Assert.Equal(new SetPiecePerson(1001, 2000000011, "Jogador Um"), routine.Taker);
        Assert.Equal([(4, "inTheBox"), (7, "inTheBox"), (5, "outOfTheBox")], routine.Categories.Select(category => (category.Type, category.Zone)));

        var air = routine.Categories[0].Spots;
        Assert.Equal(["a1", "a2"], air.Select(spot => spot.Name));
        Assert.Equal("Attack Near Post", air[0].Instruction);
        Assert.Equal(5, air[0].InstructionId);
        Assert.Equal("Jogador Dois", air[0].Player!.Name);
        Assert.Equal(new RoutineOption("Mark Keeper", false), air[0].Options[3]);
        Assert.Equal(["Go Forward", "Attack Near Post", "Attack Far Post", "Mark Keeper"], air[0].Options.Select(option => option.Label));

        var empty = routine.Categories[2].Spots[0];
        Assert.Null(empty.Instruction);
        Assert.Empty(empty.Options);
    }

    [Fact]
    public async Task The_routines_are_read_per_routine_index_with_the_kinds_game_type()
    {
        var game = new Game();

        await game.Client().GetSetPieceRoutinesAsync([SetPieceKinds.ThrowInMiddle]);

        var reads = game.Requests.Select(Uri.UnescapeDataString).Where(request => request.Contains("CurrentSetPieceRoutine.", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, reads.Count);
        Assert.All(reads, request => Assert.Contains("ctx=SetPieceType:5", request, StringComparison.Ordinal));
        Assert.Contains(reads, request => request.Contains("ctx=SetPieceRoutineIndex:0", StringComparison.Ordinal));
        Assert.Contains(reads, request => request.Contains("ctx=SetPieceRoutineIndex:1", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_set_pieces_read_without_the_set_pieces_screen_sends_only_reads()
    {
        var game = new Game();

        await game.Client().GetSetPiecesAsync();

        Assert.All(game.Methods, method => Assert.Equal(HttpMethod.Get, method));
    }

    [Fact]
    public async Task A_game_that_fails_the_set_pieces_read_is_reported_as_unavailable()
    {
        var game = new Game();
        game.Fail("/get", HttpStatusCode.InternalServerError, "System.InvalidOperationException: The game didn't send 'Team' in time.");
        game.Fail("/squad", HttpStatusCode.InternalServerError, "System.InvalidOperationException: The game didn't send 'Team.Players' in time.");

        await Assert.ThrowsAsync<GameUnavailableException>(() => game.Client().GetSetPiecesAsync());
    }

    private static string Fixture(string name)
    {
        return File.ReadAllText(Path.Combine(Path.GetDirectoryName(SourcePath())!, "Fixtures", "Tactics", name + ".json"), Encoding.UTF8);
    }

    private static string SourcePath([CallerFilePath] string path = "")
    {
        return path;
    }

    /// <summary>The plugin with the captured answers: each read gets its fixture, and anything but a read is refused.</summary>
    private sealed class Game
    {
        private static readonly string[] Names =
        [
            "overview", "enums", "instructions", "instruction-values", "team", "formation-in-possession",
            "formation-out-of-possession", "slot-positions", "lineup-in-possession", "lineup-out-of-possession",
            "effectiveness", "effectiveness-27.2.0-unavailable", "slot-0-players", "slot-1-players", "slot-2-players", "role-tables", "names", "role-fit-squad",
            "key-attributes", "set-pieces-captains", "set-pieces-admin", "set-pieces-takers-left", "set-pieces-takers-right",
            "set-pieces-squad", "set-pieces-manager", "set-pieces-routine"
        ];

        private readonly Dictionary<string, JsonNode> _fixtures = Names.ToDictionary(name => name, name => JsonNode.Parse(Fixture(name))!);
        private readonly Dictionary<string, (HttpStatusCode Status, string Body)> _failures = [];
        private readonly List<(HttpMethod Method, string Request)> _sent = [];
        private readonly HashSet<int> _evaluated = [];

        /// <summary>When set, the game lists a slot's positions only once that slot's effectiveness was read.</summary>
        public bool ListsPositionsOnlyAfterEvaluation { get; set; }
        private readonly List<(int Index, bool InPossession, long Mask)> _unmatchedRoleTables = [];

        /// <summary>The role tables asked for that weren't captured, which the plugin answers with the game's empty one.</summary>
        public IReadOnlyList<(int Index, bool InPossession, long Mask)> UnmatchedRoleTables
        {
            get
            {
                lock (_sent)
                {
                    return [.. _unmatchedRoleTables];
                }
            }
        }

        /// <summary>
        /// What the client asked of the game, apart from the values it asked about: each distinct read by endpoint, root,
        /// base, list, item, fan-out and contexts, and the first property read.
        /// </summary>
        public IReadOnlyList<string> Routes => Requests
            .Select(request =>
            {
                var query = Query(request);
                var contexts = query.GetValues("ctx")?.Select(context => context.Split(':', 2)).Select(pair =>
                    pair[0] is "TeamSelectionIndex" or "PositionMask" or "RoleMask" ? $"{pair[0]}:*" : $"{pair[0]}:{pair[1]}") ?? [];
                var parts = new[] { "root", "base", "list", "index", "itemAs", "each", "ref", "contexts" }
                    .Where(name => query[name] is not null).Select(name => $"{name}={query[name]}");
                var first = (query["props"] ?? query["ids"] ?? query["types"] ?? "").Split(',')[0];
                var path = request.Split('?')[0];

                return $"{path} {string.Join(' ', parts)} ctx=[{string.Join(',', contexts.OrderBy(context => context, StringComparer.Ordinal))}] first={first}".Replace("  ", " ").Trim();
            })
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToList();

        public IReadOnlyList<string> Requests => Sent().Select(request => request.Request).ToList();

        public IReadOnlyList<HttpMethod> Methods => Sent().Select(request => request.Method).ToList();

        /// <summary>The role tables asked for: lineup index, whether in possession, and the position mask passed.</summary>
        public IReadOnlyList<(int Index, bool InPossession, long Mask)> RoleTableRequests => Requests
            .Select(Query)
            .Where(query => (query.GetValues("props") ?? []).Any(props => props.Contains("PositionalAbilitiesRoleTable", StringComparison.Ordinal)))
            .Select(query =>
            {
                var contexts = Contexts(query);
                return (int.Parse(contexts["TeamSelectionIndex"]), bool.Parse(contexts["InPossession"]), long.Parse(contexts["PositionMask"]));
            })
            .ToList();

        public void Edit(string fixture, Action<JsonNode> change)
        {
            change(_fixtures[fixture]);
        }

        /// <summary>The game as 27.2.0 behaved: effectiveness left pending, and the players' list never sent.</summary>
        public void Unavailable(bool effectiveness = true)
        {
            _playersUnavailable = true;

            if (effectiveness)
            {
                _fixtures["effectiveness"] = JsonNode.Parse(Fixture("effectiveness-27.2.0-unavailable"))!;
            }
        }

        private bool _playersUnavailable;

        // The matchday squad's bench places by selection index (11 on): the person's database index, or null for an empty place.
        // Defaults to the first and third players of the squad fixture, and an empty third place.
        private JsonNode _bench = BenchRows([1001, 1003, null]);

        public void Bench(int?[] people)
        {
            _bench = BenchRows(people);
        }

        // The record answers, but without the dropdown (the game left the property out).
        public void BenchUnanswered()
        {
            _bench = new JsonObject { ["values"] = new JsonObject() };
        }

        private static JsonNode BenchRows(int?[] people)
        {
            var rows = new JsonArray(people.Select((person, i) => (JsonNode)new JsonObject
            {
                ["rowData"] = person is { } index
                    ? new JsonObject { ["index"] = 11 + i, ["player"] = new JsonObject { ["$ref"] = "Person", ["index"] = index } }
                    : new JsonObject { ["index"] = 11 + i }
            }).ToArray());

            return new JsonObject { ["values"] = new JsonObject { ["TeamSelectionIndexDropdown"] = rows } };
        }

        private static bool HasPeriod(Dictionary<string, string> contexts)
        {
            return contexts.GetValueOrDefault("TacticalEffectivenessComparisonPeriod") == "0";
        }

        public void Replace(string fixture, string with)
        {
            _fixtures[fixture] = JsonNode.Parse(Fixture(with))!;
        }

        private readonly List<string> _failingProps = [];

        /// <summary>The game fails every /get whose properties start with this.</summary>
        public void FailProps(string prefix)
        {
            _failingProps.Add(prefix);
        }

        public void Fail(string path, HttpStatusCode status, string reason)
        {
            _failures[path] = (status, reason);
        }

        public TacticsBridgeClient Client()
        {
            var factory = Substitute.For<IHttpClientFactory>();
            factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(new Plugin(this)) { BaseAddress = new Uri("http://localhost:5121") });
            var bridge = new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState());
            var vocabulary = new GameVocabulary(bridge);

            return new TacticsBridgeClient(bridge, vocabulary, new TeamInstructionReader(bridge, vocabulary));
        }

        private List<(HttpMethod Method, string Request)> Sent()
        {
            lock (_sent)
            {
                return [.. _sent];
            }
        }

        private static NameValueCollection Query(string request)
        {
            return HttpUtility.ParseQueryString(request.Contains('?') ? request[(request.IndexOf('?') + 1)..] : "");
        }

        private static Dictionary<string, string> Contexts(NameValueCollection query)
        {
            return (query.GetValues("ctx") ?? []).Select(context => context.Split(':', 2)).ToDictionary(pair => pair[0], pair => pair[1]);
        }

        private (HttpStatusCode, string) Answer(HttpMethod method, string request)
        {
            lock (_sent)
            {
                _sent.Add((method, request));
            }

            var path = request.Split('?')[0];

            if (_failures.TryGetValue(path, out var failure))
            {
                return failure;
            }

            if (method != HttpMethod.Get)
            {
                return (HttpStatusCode.MethodNotAllowed, "Only reads are expected.");
            }

            var query = Query(request);

            return path switch
            {
                "/enums" => Ok("enums"),
                "/instructions" => Ok("instructions"),
                "/names" => NamesOf(query["ids"]!),
                "/squad" => Ok("set-pieces-squad"),
                "/get" => Get(query),
                _ => (HttpStatusCode.NotFound, $"Not expected: {path}")
            };
        }

        private (HttpStatusCode, string) Get(NameValueCollection query)
        {
            var props = query["props"] ?? "";
            var contexts = Contexts(query);
            var inPossession = contexts.GetValueOrDefault("InPossession") == "true";

            if (_failingProps.FirstOrDefault(prefix => props.StartsWith(prefix, StringComparison.Ordinal)) is { } failing)
            {
                return (HttpStatusCode.InternalServerError, $"System.InvalidOperationException: The game didn't send '{failing}' in time.");
            }

            return props switch
            {
                "Team.Name" => Ok("team"),
                "TeamSelectionIndexDropdown" => (HttpStatusCode.OK, _bench.ToJsonString()),
                "Name,UniqueId" when query["base"] is null => Ok("set-pieces-manager"),
                _ when props.StartsWith("CurrentSetPieceRoutine.", StringComparison.Ordinal) => Ok("set-pieces-routine"),
                _ when props.StartsWith("SetPieceResponsibilites", StringComparison.Ordinal) => Ok("set-pieces-admin"),
                _ when props.StartsWith("SetPieceTakerDataForSide.", StringComparison.Ordinal) =>
                    Ok(contexts["SetPiecePitchSide"] == "0" ? "set-pieces-takers-left" : "set-pieces-takers-right"),
                _ when props.StartsWith("CurrentTacticSlot", StringComparison.Ordinal) => Ok("overview"),
                "FormationName,Formation" => Ok(inPossession ? "formation-in-possession" : "formation-out-of-possession"),
                "SelectedTeamInstructionOption" => Ok("instruction-values"),
                "TacticalEffectivenessIPPositionsList" => Sliced("slot-positions", query),
                // 27.2.0 answers a slot's effectiveness only under the comparison period its screen binds (#154).
                _ when props.StartsWith("TacticalEffectivenessForTacticSlot.", StringComparison.Ordinal) && !HasPeriod(contexts) =>
                    Sliced("effectiveness-27.2.0-unavailable", query),
                _ when props.StartsWith("TacticalEffectivenessForTacticSlot.", StringComparison.Ordinal) => Sliced("effectiveness", query),
                _ when props.StartsWith("Player.UniqueId", StringComparison.Ordinal) && (_playersUnavailable || !HasPeriod(contexts)) => (
                    HttpStatusCode.InternalServerError,
                    "System.InvalidOperationException: The game didn't send 'Team.Tactic.TacticalEffectivenessForTacticSlot.Players' in time (or it isn't a list)."),
                _ when props.StartsWith("Player.UniqueId", StringComparison.Ordinal) => Ok($"slot-{contexts["TacticIndex"]}-players"),
                _ when props.StartsWith("Captain.Name", StringComparison.Ordinal) => Ok("set-pieces-captains"),
                "KeyAttributesForRole" => KeyAttributes(contexts["RoleMask"]),
                _ when query["list"] == "Team.Players" && props.Contains("PositionalAbilitiesRoleTable", StringComparison.Ordinal) =>
                    Ok("role-fit-squad"),
                _ when props.Contains("PositionalAbilitiesRoleTable", StringComparison.Ordinal) =>
                    RoleTable(int.Parse(contexts["TeamSelectionIndex"]), inPossession, long.Parse(contexts["PositionMask"])),
                _ when props.Contains("PositionValue", StringComparison.Ordinal) =>
                    Ok(inPossession ? "lineup-in-possession" : "lineup-out-of-possession"),
                _ => (HttpStatusCode.NotFound, $"Not expected: {props}")
            };
        }

        // The captured tables are by slot and phase, and for the mask the game was asked with; any other read gets the
        // empty answer the game gave for slot 8 (a left striker) out of possession.
        private (HttpStatusCode, string) RoleTable(int index, bool inPossession, long mask)
        {
            var tables = _fixtures["role-tables"].AsObject();
            var key = $"{index}-{inPossession.ToString().ToLowerInvariant()}";

            if (tables[key] is { } table && table["positionMask"]!.GetValue<long>() == mask)
            {
                return (HttpStatusCode.OK, table["body"]!.ToJsonString());
            }

            lock (_sent)
            {
                _unmatchedRoleTables.Add((index, inPossession, mask));
            }

            return (HttpStatusCode.OK, tables["8-false"]!["body"]!.ToJsonString());
        }

        private (HttpStatusCode, string) KeyAttributes(string mask)
        {
            return _fixtures["key-attributes"][mask] is { } answer
                ? (HttpStatusCode.OK, answer.ToJsonString())
                : (HttpStatusCode.NotFound, $"No key attributes captured for role {mask}.");
        }

        private (HttpStatusCode, string) NamesOf(string ids)
        {
            var known = _fixtures["names"].AsObject();
            var names = new JsonObject();

            foreach (var id in ids.Split(','))
            {
                names[id] = known[id]?.DeepClone();
            }

            return (HttpStatusCode.OK, names.ToJsonString());
        }

        // The game answers a fan-out over the tactic slots with one item per slot asked for (TacticIndex:first:last).
        private (HttpStatusCode, string) Sliced(string fixture, NameValueCollection query)
        {
            var each = (query.GetValues("each") ?? []).Select(value => value.Split(':')).FirstOrDefault(parts => parts[0] == "TacticIndex");

            if (each is null)
            {
                return Ok(fixture);
            }

            var (first, last) = (int.Parse(each[1]), int.Parse(each[2]));
            var answer = _fixtures[fixture].DeepClone();
            var items = answer["items"]!.AsArray();
            var kept = Enumerable.Range(first, last - first + 1).Select(index => items[index]!.DeepClone()).ToList();

            lock (_sent)
            {
                if (fixture == "effectiveness")
                {
                    _evaluated.UnionWith(Enumerable.Range(first, last - first + 1));
                }
                else if (ListsPositionsOnlyAfterEvaluation)
                {
                    for (var i = 0; i < kept.Count; i++)
                    {
                        if (!_evaluated.Contains(first + i))
                        {
                            kept[i]["values"] = new JsonObject();
                        }
                    }
                }
            }

            answer["items"] = new JsonArray(kept.ToArray());
            answer["count"] = kept.Count;
            return (HttpStatusCode.OK, answer.ToJsonString());
        }

        private (HttpStatusCode, string) Ok(string fixture)
        {
            return (HttpStatusCode.OK, _fixtures[fixture].ToJsonString());
        }

        private sealed class Plugin(Game game) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                var (status, body) = game.Answer(request.Method, request.RequestUri!.PathAndQuery);
                return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
            }
        }
    }
}
