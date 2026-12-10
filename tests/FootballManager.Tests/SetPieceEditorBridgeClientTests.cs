using System.Collections.Specialized;
using System.Text.Json;
using System.Web;
using FootballManager.Application.Exceptions;
using FootballManager.Domain.Tactics;
using FootballManager.Infrastructure.Clients;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FootballManager.Tests;

// The set-piece writes are the Set Pieces screen's own events, sent through the plugin's generic /native with each record
// copied from the game by path: these pin which event, which path and which contexts each write sends.
public class SetPieceEditorBridgeClientTests
{
    private const string Allowed = "{\"allowed\":true,\"reason\":null,\"date\":\"2028-07-11\"}";

    private const string Routine = """
        {"source":{"$ref":"SetPiece"},"values":{
          "CurrentSetPieceRoutine.InTheBoxList":[
            {"SetPieceCategoryType":4,"SetPieceCategoryInstructionList":[
              {"Index":0,"Name":"a1","SetPieceInstructionOptionsList":[{"RowData":{"DisplayValue":"Go Forward"}},{"RowData":{"DisplayValue":"Attack Near Post"}}]},
              {"Index":1,"Name":"a2","SetPieceInstructionOptionsList":[{"RowData":{"DisplayValue":"Go Forward"}},{"RowData":{"DisplayValue":"Attack Near Post"}},{"RowData":{"DisplayValue":"Attack Far Post"},"Disabled":true}]}]},
            {"SetPieceCategoryType":7,"SetPieceCategoryInstructionList":[{"Index":0,"Name":"b1","SetPieceInstructionOptionsList":[]}]}],
          "CurrentSetPieceRoutine.OutTheBoxList":[
            {"SetPieceCategoryType":5,"SetPieceCategoryInstructionList":[{"Index":0,"Name":"d1","SetPieceInstructionOptionsList":[]},{"Index":1,"Name":"d2","SetPieceInstructionOptionsList":[]}]}]}}
        """;

    private const string Add = """
        {"source":{"$ref":"SetPiece"},"values":{
          "SetPieceTakerDataForSide.SetPieceTacticalType":5,
          "SetPiecePenaltyTakersList":[{"Index":0,"player":{"$ref":"Person","index":1001}}],
          "SetPiecePenaltyCandidatesList":[{"$ref":"Person","index":1002}]}}
        """;

    private readonly RouteHandler _plugin;
    private readonly SetPieceEditorBridgeClient _client;

    public SetPieceEditorBridgeClientTests()
    {
        _plugin = new RouteHandler(path => path switch
        {
            _ when path.StartsWith("/write-check", StringComparison.Ordinal) => Allowed,
            _ when path.StartsWith("/squad", StringComparison.Ordinal) =>
                """{"count":2,"items":[{"source":{"$ref":"Person","index":1001},"values":{"UniqueId":2000000011}},{"source":{"$ref":"Person","index":1002},"values":{"UniqueId":2000000012}}]}""",
            _ when Uri.UnescapeDataString(path).Contains("CurrentSetPieceRoutine.InTheBoxList", StringComparison.Ordinal) => Routine,
            _ when Uri.UnescapeDataString(path).Contains("SetPieceTacticalType", StringComparison.Ordinal) => Add,
            _ => "{}"
        });

        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(_plugin) { BaseAddress = new Uri("http://localhost:5121") });
        _client = new SetPieceEditorBridgeClient(new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState()));
    }

    private NameValueCollection Sent()
    {
        var native = _plugin.Paths.Last(path => path.StartsWith("/native", StringComparison.Ordinal));
        return HttpUtility.ParseQueryString(native[(native.IndexOf('?') + 1)..]);
    }

    private static JsonElement Data(NameValueCollection query) => JsonDocument.Parse(query["data"]!).RootElement;

    [Fact]
    public async Task A_taker_is_removed_by_the_screens_event_with_its_row_copied_from_the_game()
    {
        await _client.RemoveTakerAsync(SetPieceKinds.Corners, "right", 2);

        var sent = Sent();
        Assert.Equal("EventFmxSetPieceTakerRemoveFromList", sent["event"]);
        Assert.Equal("Data:@SetPieceTakerDataForSide.SetPieceTakerList[Index=2]", sent["field"]);
        Assert.Equal("Team.Tactic.SetPiece", sent["base"]);
        Assert.Equal("true", sent["confirm"]);
        Assert.Contains("SetPiecePitchSide:1", sent.GetValues("ctx")!);
        Assert.Contains("SetPieceType:0", sent.GetValues("ctx")!);
        Assert.Contains("Boolean:true", sent.GetValues("ctx")!);
        Assert.Equal("true", sent["contexts"]);
    }

    [Fact]
    public async Task A_taker_is_moved_with_its_row_and_the_new_place()
    {
        await _client.MoveTakerAsync(SetPieceKinds.FreeKickLong, "left", 2, 0);

        var sent = Sent();
        Assert.Equal("EventFmxSetPieceTakerMove", sent["event"]);
        Assert.Equal("@SetPieceTakerDataForSide.SetPieceTakerList[Index=2]", Data(sent).GetProperty("Element").GetString());
        Assert.Equal(0, Data(sent).GetProperty("ElementIndex").GetInt32());
        Assert.Contains("SetPieceType:4", sent.GetValues("ctx")!);
        Assert.Contains("SetPiecePitchSide:0", sent.GetValues("ctx")!);
    }

    [Fact]
    public async Task Takers_are_added_as_a_list_of_candidate_rows_with_their_person_taken_from_where_the_game_holds_it()
    {
        await _client.AddTakersAsync(SetPieceKinds.Corners, "left", [1001, 1002]);

        var sent = Sent();
        Assert.Equal("EventFmxAddSetPieceLeftFooter", sent["event"]);

        var rows = Data(sent).EnumerateArray().ToList();
        Assert.Equal(2, rows.Count);
        Assert.Equal(5, rows[0].GetProperty("SetPieceType").GetInt32());
        Assert.Equal("u:2", rows[0].GetProperty("SetPieceSide").GetString());
        Assert.Equal(1001, rows[0].GetProperty("Index").GetInt32());
        Assert.Equal("@SetPiecePenaltyTakersList[index=1001].player", rows[0].GetProperty("player").GetString());
        Assert.Equal("@SetPiecePenaltyCandidatesList[index=1002]", rows[1].GetProperty("player").GetString());
    }

    [Fact]
    public async Task The_right_footed_list_is_added_to_with_the_right_footer_event()
    {
        await _client.AddTakersAsync(SetPieceKinds.Corners, "right", [1001]);

        Assert.Equal("EventFmxAddSetPieceRightFooter", Sent()["event"]);
        Assert.Contains("SetPiecePitchSide:1", Sent().GetValues("ctx")!);
    }

    [Fact]
    public async Task A_person_the_game_offers_no_reference_to_is_refused_before_anything_is_sent()
    {
        await Assert.ThrowsAsync<GameRejectedException>(() => _client.AddTakersAsync(SetPieceKinds.Corners, "left", [9999]));

        Assert.DoesNotContain(_plugin.Paths, path => path.StartsWith("/native", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("left", 0)]
    [InlineData("right", 1)]
    [InlineData("both", 2)]
    public async Task The_assistant_is_asked_with_the_games_number_for_the_feet(string feet, int value)
    {
        await _client.AskAssistantAsync(SetPieceKinds.Corners, feet);

        var sent = Sent();
        Assert.Equal("EventFmxSetPieceAskToAssignTakers", sent["event"]);
        Assert.Equal($"u:{value}", Data(sent).GetProperty("PropertyValue").GetString());
    }

    [Fact]
    public async Task A_penalty_taker_is_moved_with_its_row_from_the_penalty_list()
    {
        await _client.MovePenaltyTakerAsync(3, 0);

        var sent = Sent();
        Assert.Equal("EventFmxSetPiecePenaltyCandidatesMove", sent["event"]);
        Assert.Equal("@SetPiecePenaltyTakersList[Index=3]", Data(sent).GetProperty("Element").GetString());
        Assert.Equal(0, Data(sent).GetProperty("ElementIndex").GetInt32());
    }

    [Fact]
    public async Task An_instruction_is_the_options_own_row_picked_by_position_in_the_spots_list()
    {
        await _client.SetInstructionAsync(SetPieceKinds.Corners, 1, 4, 1, "attack near post");

        var sent = Sent();
        Assert.Equal("EventFmxSetPieceInstrChanged", sent["event"]);
        Assert.Equal(
            "Data:@CurrentSetPieceRoutine.InTheBoxList[0].SetPieceCategoryInstructionList.1.SetPieceInstructionOptionsList.1.RowData",
            sent["field"]);
        Assert.Contains("SetPieceRoutineIndex:1", sent.GetValues("ctx")!);
    }

    [Fact]
    public async Task An_option_the_game_disables_or_doesnt_offer_is_refused()
    {
        var disabled = await Assert.ThrowsAsync<GameRejectedException>(
            () => _client.SetInstructionAsync(SetPieceKinds.Corners, 0, 4, 1, "Attack Far Post"));

        Assert.Contains("doesn't offer", disabled.Message);
        Assert.DoesNotContain(_plugin.Paths, path => path.StartsWith("/native", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_spot_is_dragged_onto_another_as_the_screens_drag_and_drop_sends_it()
    {
        await _client.MoveSpotAsync(SetPieceKinds.Corners, 0, 4, 1, 5, 0);

        var sent = Sent();
        Assert.Equal("EventFmxSetPieceInstructionDragged", sent["event"]);

        var data = Data(sent);
        Assert.Equal("Record", data.GetProperty("$type").GetString());
        Assert.Equal("@CurrentSetPieceRoutine.InTheBoxList[0].SetPieceCategoryInstructionList.1", data.GetProperty("DragData").GetProperty("DragData").GetString());
        Assert.Equal("@CurrentSetPieceRoutine.OutTheBoxList[0].SetPieceCategoryInstructionList.0", data.GetProperty("DropData").GetProperty("DropData").GetString());
        Assert.Equal("u:0", data.GetProperty("DragData").GetProperty("DragDropExtraData1").GetString());
        Assert.Equal(1, data.GetProperty("DropData").GetProperty("DragDropExtraData2").GetInt32());
    }

    [Fact]
    public async Task Game_indexes_come_by_fm_id_and_leave_out_players_outside_the_squad()
    {
        var indexes = await _client.GetGameIndexesAsync([2000000012, 5]);

        Assert.Equal(new Dictionary<int, int> { [2000000012] = 1002 }, indexes);
    }
}
