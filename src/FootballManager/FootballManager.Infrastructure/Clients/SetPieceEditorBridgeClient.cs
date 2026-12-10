using System.Text.Json;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Domain.Tactics;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos.Tactics;

namespace FootballManager.Infrastructure.Clients;

// Writes the active tactic's set pieces the way the Set Pieces screen's own controls do: each is the screen's event sent
// to the tactic's SetPiece record, its data built from the game's own rows (the plugin copies them by path, so the
// records have the types the game sent). The screen needn't be open. Every event is sent as the game itself sent it
// (see /events), and the caller reads back what the game holds.
internal sealed class SetPieceEditorBridgeClient(GameBridge bridge) : ISetPieceEditorGameClient
{
    private const string LeftFoot = "left";
    private const string RightFoot = "right";

    // A taker row's side in the list the add events carry (the game's "not placed yet"), as the screen sends it.
    // (unsigned, as the screen sends it).
    private const string CandidateSide = "u:2";
    private const string TakerRow = TacticConstants.SetPieceTakerList + "[Index={0}]";

    public async Task<Dictionary<int, int>> GetGameIndexesAsync(IReadOnlyCollection<int> playerIds, CancellationToken cancellationToken = default)
    {
        var squad = await bridge.GetSquadAsync<BridgePersonNameDto>(["UniqueId"], cancellationToken);
        var wanted = playerIds.ToHashSet();

        return squad.Items
            .Where(item => item.Source?.Index is not null && item.Values.UniqueId is { } id && wanted.Contains(id))
            .GroupBy(item => item.Values.UniqueId!.Value)
            .ToDictionary(group => group.Key, group => group.First().Source!.Index!.Value);
    }

    public Task RemoveTakerAsync(string kind, string foot, int position, CancellationToken cancellationToken = default)
    {
        return SendAsync(OnTakers(kind, foot), TacticConstants.TakerRemoveEvent, ("field", $"Data:@{string.Format(TakerRow, position)}"), cancellationToken);
    }

    public Task PrepareAddAsync(string kind, string foot, IReadOnlyList<int> gameIndexes, CancellationToken cancellationToken = default)
    {
        return RowsAsync(kind, foot, gameIndexes, cancellationToken);
    }

    public async Task AddTakersAsync(string kind, string foot, IReadOnlyList<int> gameIndexes, CancellationToken cancellationToken = default)
    {
        var rows = await RowsAsync(kind, foot, gameIndexes, cancellationToken);

        await SendAsync(
            OnTakers(kind, foot),
            foot == LeftFoot ? TacticConstants.TakerAddLeftEvent : TacticConstants.TakerAddRightEvent,
            ("data", JsonSerializer.Serialize(rows)), cancellationToken);
    }

    // The candidate rows an add carries, each with the place its person is taken from. Throws when the game doesn't give
    // the kind's type or a reference to a person: nothing has been sent by then.
    private async Task<List<Dictionary<string, object>>> RowsAsync(
        string kind, string foot, IReadOnlyList<int> gameIndexes, CancellationToken cancellationToken)
    {
        // The kind's tactical type, and a place to take each person's reference from: the penalty list, else its candidates.
        var known = (await bridge.GetRecordAsync<BridgeSetPieceAddDto>(
            OnTakers(kind, foot).Props([
                TacticConstants.SetPieceTacticalType, TacticConstants.SetPiecePenaltyTakers, TacticConstants.SetPiecePenaltyCandidates]),
            cancellationToken)).Values;

        var type = known.TacticalType ?? throw new GameRejectedException($"The game didn't say the tactical type of {kind}.");
        var penalty = (known.PenaltyTakers ?? []).Select(taker => taker.Player?.Index).OfType<int>().ToHashSet();
        var candidates = (known.PenaltyCandidates ?? []).Select(person => person.Index).OfType<int>().ToHashSet();

        return gameIndexes.Select(index => new Dictionary<string, object>
        {
            ["SetPieceType"] = type,
            ["SetPieceSide"] = CandidateSide,
            ["Index"] = index,
            ["player"] = penalty.Contains(index) ? $"@{TacticConstants.SetPiecePenaltyTakers}[index={index}].player"
                : candidates.Contains(index) ? $"@{TacticConstants.SetPiecePenaltyCandidates}[index={index}]"
                : throw new GameRejectedException($"The game offers no reference to the person with game index {index}.")
        }).ToList();
    }

    public Task MoveTakerAsync(string kind, string foot, int from, int to, CancellationToken cancellationToken = default)
    {
        var data = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["Element"] = $"@{string.Format(TakerRow, from)}",
            ["ElementIndex"] = to
        });

        return SendAsync(OnTakers(kind, foot), TacticConstants.TakerMoveEvent, ("data", data), cancellationToken);
    }

    public Task AskAssistantAsync(string kind, string feet, CancellationToken cancellationToken = default)
    {
        var (label, value) = feet switch
        {
            LeftFoot => ("Ask to assign left side", 0),
            RightFoot => ("Ask to assign right side", 1),
            _ => ("Ask to assign both sides", 2)
        };

        // The unsigned value is the game's number for the choice; the label only names it.
        var data = JsonSerializer.Serialize(new Dictionary<string, object> { ["DisplayValue"] = label, ["PropertyValue"] = $"u:{value}" });
        return SendAsync(OnTakers(kind, LeftFoot), TacticConstants.AskToAssignEvent, ("data", data), cancellationToken);
    }

    public Task MovePenaltyTakerAsync(int from, int to, CancellationToken cancellationToken = default)
    {
        var data = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["Element"] = $"@{TacticConstants.SetPiecePenaltyTakers}[Index={from}]",
            ["ElementIndex"] = to
        });

        return SendAsync(OnTakers(SetPieceKinds.Corners, LeftFoot), TacticConstants.PenaltyMoveEvent, ("data", data), cancellationToken);
    }

    public async Task SetInstructionAsync(
        string kind, int routine, int category, int slot, string label, CancellationToken cancellationToken = default)
    {
        var (list, categoryAt, slotAt, optionAt) = await FindAsync(kind, routine, category, slot, label, cancellationToken);
        var option = $"@{TacticConstants.SetPieceRoutine}.{list}[{categoryAt}].SetPieceCategoryInstructionList.{slotAt}" +
                     $".SetPieceInstructionOptionsList.{optionAt}.RowData";

        await SendAsync(OnRoutine(kind, routine), TacticConstants.InstructionChangedEvent, ("field", $"Data:{option}"), cancellationToken);
    }

    public async Task MoveSpotAsync(
        string kind, int routine, int fromCategory, int fromSlot, int toCategory, int toSlot, CancellationToken cancellationToken = default)
    {
        var from = await FindAsync(kind, routine, fromCategory, fromSlot, null, cancellationToken);
        var to = await FindAsync(kind, routine, toCategory, toSlot, null, cancellationToken);

        Dictionary<string, object> Drag(string name, (string List, int Category, int Slot, int Option) at)
        {
            return new Dictionary<string, object>
            {
                ["$type"] = "Record",
                [name] = $"@{TacticConstants.SetPieceRoutine}.{at.List}[{at.Category}].SetPieceCategoryInstructionList.{at.Slot}",
                ["DragDropExtraData1"] = "u:0",
                ["DragDropExtraData2"] = 1,
                ["DragDropExtraData3"] = 0
            };
        }

        var data = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["$type"] = "Record",
            ["DragData"] = Drag("DragData", from),
            ["DropData"] = Drag("DropData", to)
        });

        await SendAsync(OnRoutine(kind, routine), TacticConstants.InstructionDraggedEvent, ("data", data), cancellationToken);
    }

    // Where a spot is in the routine's two lists of categories (by position, which is how the plugin's paths pick), and
    // the position of the instruction asked for among the options the spot offers.
    private async Task<(string List, int Category, int Slot, int Option)> FindAsync(
        string kind, int routine, int category, int slot, string? label, CancellationToken cancellationToken)
    {
        var read = (await bridge.GetRecordAsync<BridgeSetPieceRoutineDto>(
            OnRoutine(kind, routine).Props([
                TacticConstants.SetPieceRoutine + ".InTheBoxList", TacticConstants.SetPieceRoutine + ".OutTheBoxList"]),
            cancellationToken)).Values;

        foreach (var (list, categories) in new[] { ("InTheBoxList", read.InTheBox), ("OutTheBoxList", read.OutOfTheBox) })
        {
            var categoryAt = (categories ?? []).FindIndex(found => found.SetPieceCategoryType == category);

            if (categoryAt < 0)
            {
                continue;
            }

            var spots = categories![categoryAt].SetPieceCategoryInstructionList ?? [];
            var slotAt = spots.FindIndex(spot => spot.Index == slot);

            if (slotAt < 0)
            {
                throw new GameRejectedException($"Category {category} has no spot {slot} in the {kind} routine {routine}.");
            }

            var optionAt = label is null
                ? 0
                : (spots[slotAt].SetPieceInstructionOptionsList ?? []).FindIndex(option =>
                    string.Equals(option.RowData?.DisplayValue, label, StringComparison.OrdinalIgnoreCase) && option.Disabled != true);

            return optionAt >= 0
                ? (list, categoryAt, slotAt, optionAt)
                : throw new GameRejectedException($"The game doesn't offer '{label}' for that spot.");
        }

        throw new GameRejectedException($"The {kind} routine {routine} has no category {category}.");
    }

    // The tactic's SetPiece record with the contexts the screen's lists are read with.
    private static BridgeQuery OnTakers(string kind, string foot)
    {
        return Base()
            .Context(TacticConstants.SetPieceType, (long)TypeOf(kind))
            .Context(TacticConstants.SetPieceSide, foot == RightFoot ? 1L : 0L)
            .Context(TacticConstants.SetPieceScenario, TacticConstants.SetPieceScenarioDefault);
    }

    private static BridgeQuery OnRoutine(string kind, int routine)
    {
        return OnTakers(kind, LeftFoot).Context(TacticConstants.SetPieceRoutineIndex, (long)routine);
    }

    private static BridgeQuery Base()
    {
        return BridgeQuery.FromHuman()
            .Base(TacticConstants.SetPieceBase)
            .Context(TacticConstants.TacticFlag, true)
            .WithHumanAndTeam();
    }

    private static int TypeOf(string kind)
    {
        return SetPieceKinds.TypeOf(kind) ?? throw new GameRejectedException($"'{kind}' isn't a kind of set piece.");
    }

    private async Task SendAsync(BridgeQuery on, string name, (string Name, string Value) data, CancellationToken cancellationToken)
    {
        await bridge.WriteAsync<JsonElement>(
            on.ToWrite("/native", ("event", name), data, ("template", "none")), cancellationToken);
    }
}
