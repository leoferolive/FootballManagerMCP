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
        new MappingConfig().Register(TypeAdapterConfig.GlobalSettings);
    }

    [Fact]
    public async Task The_active_tactic_comes_with_formations_style_and_team_instructions()
    {
        var tactics = await new Game().Client().GetTacticsAsync();

        Assert.Equal("Ituano", tactics.TeamName);

        var active = tactics.Active;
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
        Assert.True(active.TeamInstructions.Count > 11);
    }

    [Fact]
    public async Task Team_instructions_fall_back_to_the_games_names_until_its_tactics_screen_was_opened()
    {
        var game = new Game();
        game.Fail("/instructions", HttpStatusCode.ServiceUnavailable, "The tactics screen hasn't been opened yet.");

        var instructions = (await game.Client().GetTacticsAsync()).Active.TeamInstructions;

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
        Assert.Equal(["Leandro", "Erick", "Vitão"], slots[0].Lineup.Take(3).Select(position => position.PlayerName));
        Assert.Equal(new Rating(57, 57), slots[0].Lineup[0].Effectiveness);
        Assert.Equal(new Rating(52, 52), slots[1].Lineup[0].Effectiveness);
        Assert.Equal(new Rating(55, 55), slots[2].Lineup[0].Effectiveness);
        Assert.Equal(2000094280, slots[2].Lineup[0].PlayerId);
    }

    [Fact]
    public async Task The_game_warnings_of_a_slot_are_listed()
    {
        var game = new Game();
        game.Edit("effectiveness", json =>
            json["items"]![1]!["values"]!["TacticalEffectivenessForTacticSlot.StatusFlags"]!["PlayerBelowThresholdWarning"] = true);

        var slots = (await game.Client().GetTacticsAsync()).Slots;

        Assert.Empty(slots[0].Effectiveness!.Warnings);
        Assert.Single(slots[1].Effectiveness!.Warnings);
    }

    [Fact]
    public async Task The_lineup_pairs_each_slot_with_its_player_and_both_phases()
    {
        var lineup = (await new Game().Client().GetTacticsAsync()).Active.Lineup;

        Assert.Equal(Enumerable.Range(0, 11), lineup.Select(position => position.Index));
        Assert.Equal(["Leandro", "Erick", "Vitão"], lineup.Take(3).Select(position => position.PlayerName));
        Assert.Equal(2000094280, lineup[0].PlayerId);

        var goalkeeper = lineup[0];
        Assert.Equal("GK", goalkeeper.InPossession.Position?.Code);
        Assert.Equal("GK", goalkeeper.OutOfPossession.Position?.Code);
    }

    [Fact]
    public async Task A_lineup_slots_role_comes_from_the_players_role_table_at_the_slots_position()
    {
        var lineup = (await new Game().Client().GetTacticsAsync()).Active.Lineup;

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
        var lineup = (await new Game().Client().GetTacticsAsync()).Active.Lineup;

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

        var lineup = (await game.Client().GetTacticsAsync()).Active.Lineup;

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

        var lineup = (await game.Client().GetTacticsAsync()).Active.Lineup;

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

        var inPossession = (await game.Client().GetTacticsAsync()).Active.Lineup[6].InPossession;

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

        var inPossession = (await game.Client().GetTacticsAsync()).Active.Lineup[6].InPossession;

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

        var lineup = (await game.Client().GetTacticsAsync()).Active.Lineup;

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

    // SlotLineup: a slot's labels by lineup index, with the players the game puts there.

    [Fact]
    public void A_slots_lineup_labels_each_player_by_index()
    {
        var lineup = TacticsBridgeClient.SlotLineup(Positions(0), Players(0));

        Assert.Equal(Enumerable.Range(0, 11), lineup.Select(position => position.Index));
        Assert.Equal(
            ["GR (GRC)", "DD (LI)", "DCD (CC)", "DCE (CC)", "DAE (AP)", "MDCD (MAA)", "MOC (CJA)", "MDCE (CJR)", "MOD (EAI)", "MOE (AI)", "PLC (AA)"],
            lineup.Select(position => position.InPossession));
        Assert.Equal(["Leandro", "Erick", "Vitão"], lineup.Take(3).Select(position => position.PlayerName));
        Assert.Equal(2000094280, lineup[0].PlayerId);
        Assert.Equal(new Rating(57, 57), lineup[0].Effectiveness);
        Assert.Equal("Diego Minete", lineup[10].PlayerName);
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
            "effectiveness", "slot-0-players", "slot-1-players", "slot-2-players", "role-tables", "names"
        ];

        private readonly Dictionary<string, JsonNode> fixtures = Names.ToDictionary(name => name, name => JsonNode.Parse(Fixture(name))!);
        private readonly Dictionary<string, (HttpStatusCode Status, string Body)> failures = [];
        private readonly List<(HttpMethod Method, string Request)> sent = [];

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
            change(fixtures[fixture]);
        }

        public void Fail(string path, HttpStatusCode status, string reason)
        {
            failures[path] = (status, reason);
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
            lock (sent)
            {
                return [.. sent];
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
            lock (sent)
            {
                sent.Add((method, request));
            }

            var path = request.Split('?')[0];

            if (failures.TryGetValue(path, out var failure))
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
                "/get" => Get(query),
                _ => (HttpStatusCode.NotFound, $"Not expected: {path}")
            };
        }

        private (HttpStatusCode, string) Get(NameValueCollection query)
        {
            var props = query["props"] ?? "";
            var contexts = Contexts(query);
            var inPossession = contexts.GetValueOrDefault("InPossession") == "true";

            return props switch
            {
                "Team.Name" => Ok("team"),
                _ when props.StartsWith("CurrentTacticSlot", StringComparison.Ordinal) => Ok("overview"),
                "FormationName,Formation" => Ok(inPossession ? "formation-in-possession" : "formation-out-of-possession"),
                "SelectedTeamInstructionOption" => Ok("instruction-values"),
                "TacticalEffectivenessIPPositionsList" => Ok("slot-positions"),
                _ when props.StartsWith("TacticalEffectivenessForTacticSlot.", StringComparison.Ordinal) => Ok("effectiveness"),
                _ when props.StartsWith("Player.UniqueId", StringComparison.Ordinal) => Ok($"slot-{contexts["TacticIndex"]}-players"),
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
            var tables = fixtures["role-tables"].AsObject();
            var key = $"{index}-{inPossession.ToString().ToLowerInvariant()}";

            if (tables[key] is { } table && table["positionMask"]!.GetValue<long>() == mask)
            {
                return (HttpStatusCode.OK, table["body"]!.ToJsonString());
            }

            return (HttpStatusCode.OK, tables["8-false"]!["body"]!.ToJsonString());
        }

        private (HttpStatusCode, string) NamesOf(string ids)
        {
            var known = fixtures["names"].AsObject();
            var names = new JsonObject();

            foreach (var id in ids.Split(','))
            {
                names[id] = known[id]?.DeepClone();
            }

            return (HttpStatusCode.OK, names.ToJsonString());
        }

        private (HttpStatusCode, string) Ok(string fixture)
        {
            return (HttpStatusCode.OK, fixtures[fixture].ToJsonString());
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
