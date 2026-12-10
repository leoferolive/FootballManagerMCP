using FluentResults;
using Microsoft.Extensions.Logging;

using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Domain.Tactics;
using FootballManager.Domain.Tactics.Editing;
using FootballManager.Domain.Writes;

namespace FootballManager.Application.Services;

public interface ISetPieceEditingService
{
    /// <summary>
    /// Changes the set pieces the way the Set Pieces screen does: takers, penalty order, assistant fill and routine spots.
    /// Writes only with <paramref name="apply"/>; a dry run plans from what the game holds.
    /// </summary>
    Task<Result<SetPieceEdit>> SetAsync(SetPieceChanges changes, bool apply, CancellationToken cancellationToken = default);
}

// Plans each change from what the game holds, then sends the screen's events one at a time and reads the game back after
// each: a step is Done only when the game shows it. The first failed step stops the run. Refused when the manager has
// handed the matching work to someone else (the user takes it back in the game).
public class SetPieceEditingService(
    ITacticsGameClient reads, ISetPieceEditorGameClient writes, IStatusGameClient status, ILogger<SetPieceEditingService>? logger = null)
    : ISetPieceEditingService
{
    /// <summary>The first plugin whose generic /native builds lists, which adding takers needs (the add events carry one).</summary>
    public static readonly Version PluginWithAdds = new(0, 15, 0);

    public const string Left = "left";
    public const string Right = "right";
    public const string Both = "both";

    /// <summary>How many times, and how far apart, the game is read for a step to show after it was sent.</summary>
    public static readonly int SettleChecks = 5;

    public static TimeSpan SettlePoll { get; set; } = TimeSpan.FromMilliseconds(300);

    private const string CancelledNote = "The request was cancelled partway: the steps marked Done were applied, the rest weren't sent. Check get_tactics before trying again.";

    public async Task<Result<SetPieceEdit>> SetAsync(SetPieceChanges changes, bool apply, CancellationToken cancellationToken = default)
    {
        var errors = ValidateShape(changes);

        if (errors.Count > 0)
        {
            return Result.Fail<SetPieceEdit>(errors);
        }

        try
        {
            var state = await reads.GetSetPiecesAsync(cancellationToken);
            var ids = changes.Takers.SelectMany(change => change.Players).Concat(changes.PenaltyOrder ?? []).Distinct().ToList();
            var indexes = ids.Count == 0 ? [] : await writes.GetGameIndexesAsync(ids, cancellationToken);
            var routineKinds = changes.Instructions.Select(change => change.Kind).Concat(changes.Moves.Select(move => move.Kind)).Distinct().ToList();
            var routines = routineKinds.Count == 0 ? [] : await reads.GetSetPieceRoutinesAsync(routineKinds, cancellationToken);

            errors = ValidateAgainst(changes, state, indexes, routines);

            if (errors.Count == 0)
            {
                errors.AddRange(await CheckAddsAsync(changes, state, indexes, cancellationToken));
            }

            if (errors.Count > 0)
            {
                return Result.Fail<SetPieceEdit>(errors);
            }

            var edit = new SetPieceEdit { Applied = apply };

            try
            {
                await new Run(reads, writes, edit, apply, indexes, cancellationToken).RunAsync(changes, state, routines);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested && edit.AnyWritten)
            {
                edit.Notes.Add(CancelledNote);
            }
            catch (GameUnavailableException exception) when (edit.Steps.Any(step => step.Status == EditStepStatus.Done))
            {
                edit.Notes.Add($"The game stopped answering partway ({exception.Message}). The steps marked Done were applied, " +
                               "the others weren't: check get_tactics before trying again.");
                edit.Steps.Add(new TacticEditStep { Action = "Read set pieces", Status = EditStepStatus.Failed, Detail = exception.Message });
            }

            if (cancellationToken.IsCancellationRequested && edit.AnyWritten)
            {
                CancelledWrites.Log(logger, "set_set_pieces", edit.Summary,
                    edit.Steps.Select(step => $"{step.Action} {step.Subject} {step.To}: {step.Status}"), edit.Notes);
            }

            return Result.Ok(edit);
        }
        catch (GameUnavailableException exception)
        {
            return Result.Fail<SetPieceEdit>(new GameUnavailableError(exception.Message));
        }
        catch (GameRejectedException exception)
        {
            return Result.Fail<SetPieceEdit>(new ValidationError("game", [exception.Message]));
        }
    }

    // The players a taker list would gain: everything an add needs is checked now, before any step, so a plan that can't
    // add is refused whole instead of removing first (which would leave the list shorter).
    private async Task<List<IError>> CheckAddsAsync(
        SetPieceChanges changes, SetPieces state, Dictionary<int, int> indexes, CancellationToken cancellationToken)
    {
        var errors = new List<IError>();
        var adds = changes.Takers
            .Select(change => (Change: change, New: change.Players.Select(id => indexes[id])
                .Where(index => !TakerList(state, change.Kind, change.Foot)!.Any(person => person.GameIndex == index)).ToList()))
            .Where(item => item.New.Count > 0)
            .ToList();

        if (adds.Count == 0)
        {
            return errors;
        }

        var version = (await status.ReadAsync(cancellationToken)).Plugin.Version;

        if (!Version.TryParse(version, out var running) || running < PluginWithAdds)
        {
            errors.Add(new ValidationError("takers", [
                $"Adding takers needs plugin {PluginWithAdds} or newer; the game runs {version ?? "an unknown version"}. Rebuild the plugin " +
                "(game closed). Nothing was changed. Lists that only remove or reorder players don't need it."]));
            return errors;
        }

        foreach (var (change, added) in adds)
        {
            try
            {
                await writes.PrepareAddAsync(change.Kind, change.Foot, added, cancellationToken);
            }
            catch (GameRejectedException exception)
            {
                errors.Add(new ValidationError("takers", [$"{change.Kind}, {change.Foot} foot can't take new players: {exception.Message} Nothing was changed."]));
            }
        }

        return errors;
    }

    private static List<IError> ValidateShape(SetPieceChanges changes)
    {
        var errors = new List<IError>();

        void Add(string property, string message) => errors.Add(new ValidationError(property, [message]));

        if (changes.Takers.Count == 0 && changes.Assistant.Count == 0 && changes.PenaltyOrder is null
            && changes.Instructions.Count == 0 && changes.Moves.Count == 0)
        {
            Add("changes", "Nothing to change: give takers, assistant, penaltyOrder, instructions or moves.");
        }

        for (var i = 0; i < changes.Takers.Count; i++)
        {
            var change = changes.Takers[i];
            CheckKind($"takers[{i}].kind", change.Kind, SetPieceKinds.WithTakers, Add);

            if (change.Foot is not (Left or Right))
            {
                Add($"takers[{i}].foot", "Must be 'left' or 'right': the foot of the takers in that list.");
            }

            if (change.Players.Distinct().Count() != change.Players.Count)
            {
                Add($"takers[{i}].players", "A player is named twice.");
            }
        }

        if (changes.Takers.GroupBy(change => (change.Kind, change.Foot)).Any(group => group.Count() > 1))
        {
            Add("takers", "A kind and foot is named twice: give each list once, in full.");
        }

        for (var i = 0; i < changes.Assistant.Count; i++)
        {
            CheckKind($"assistant[{i}].kind", changes.Assistant[i].Kind, SetPieceKinds.WithTakers, Add);

            if (changes.Assistant[i].Feet is not (Left or Right or Both))
            {
                Add($"assistant[{i}].feet", "Must be 'left', 'right' or 'both'.");
            }

            if (changes.Takers.Any(change => change.Kind == changes.Assistant[i].Kind))
            {
                Add($"assistant[{i}]", $"{changes.Assistant[i].Kind} also has a taker list in this request. The assistant's pick can't be planned: " +
                                       "ask the assistant first, then adjust the list in a second call.");
            }
        }

        if (changes.PenaltyOrder is { } order && order.Distinct().Count() != order.Count)
        {
            Add("penaltyOrder", "A player is named twice.");
        }

        for (var i = 0; i < changes.Instructions.Count; i++)
        {
            CheckKind($"instructions[{i}].kind", changes.Instructions[i].Kind, SetPieceKinds.WithRoutines, Add);

            if (string.IsNullOrWhiteSpace(changes.Instructions[i].Instruction))
            {
                Add($"instructions[{i}].instruction", "Name the instruction by its label as get_tactics shows it (the game's language).");
            }
        }

        for (var i = 0; i < changes.Moves.Count; i++)
        {
            CheckKind($"moves[{i}].kind", changes.Moves[i].Kind, SetPieceKinds.WithRoutines, Add);
        }

        if (changes.Moves.GroupBy(move => (move.Kind, move.Routine)).Any(group => group.Count() > 1))
        {
            Add("moves", "One move per routine in a call: a move changes the spots' places, so the next one can't be planned. Call again.");
        }

        return errors;
    }

    private static void CheckKind(string property, string kind, IReadOnlyList<string> allowed, Action<string, string> add)
    {
        if (!allowed.Contains(kind))
        {
            add(property, $"Unknown kind '{kind}'. Use one of: {string.Join(", ", allowed)}.");
        }
    }

    private static List<IError> ValidateAgainst(
        SetPieceChanges changes, SetPieces state, Dictionary<int, int> indexes, List<SetPieceRoutines> routines)
    {
        var errors = new List<IError>();

        void Add(string property, string message) => errors.Add(new ValidationError(property, [message]));

        var takersWork = changes.Takers.Count > 0 || changes.Assistant.Count > 0 || changes.PenaltyOrder is not null;

        if (takersWork && state.Responsibility?.Takers?.ManagerControls != true)
        {
            Add("responsibility", Delegation("takers", state.Responsibility?.Takers));
        }

        if (changes.Instructions.Count > 0 || changes.Moves.Count > 0)
        {
            foreach (var (name, responsible) in new[] { ("tactic", state.Responsibility?.Tactic), ("personnel", state.Responsibility?.Personnel) })
            {
                if (responsible?.ManagerControls != true)
                {
                    Add("responsibility", Delegation($"set-piece {name}", responsible));
                }
            }
        }

        foreach (var id in changes.Takers.SelectMany(change => change.Players).Concat(changes.PenaltyOrder ?? []).Distinct().Where(id => !indexes.ContainsKey(id)))
        {
            Add("players", $"Player {id} isn't in the first-team squad (ids are the ones get_squad gives).");
        }

        for (var i = 0; i < changes.Takers.Count; i++)
        {
            if (TakerList(state, changes.Takers[i].Kind, changes.Takers[i].Foot) is null)
            {
                Add($"takers[{i}]", $"The game didn't send the {changes.Takers[i].Kind} takers, so the list can't be planned: " +
                                    "check get_tactics includeSetPieces for the reason.");
            }
        }

        if (changes.PenaltyOrder is { } order && state.PenaltyTakers is null)
        {
            Add("penaltyOrder", "The game didn't send the penalty takers, so the order can't be planned.");
        }
        else if (changes.PenaltyOrder is { } named && state.PenaltyTakers is { } listed)
        {
            foreach (var id in named.Where(id => indexes.TryGetValue(id, out var index) && listed.All(person => person.GameIndex != index)))
            {
                Add("penaltyOrder", $"Player {id} isn't in the game's penalty list ({listed.Count} players): the order can only move the ones it lists.");
            }
        }

        foreach (var (change, i) in changes.Instructions.Select((change, i) => (change, i)))
        {
            var spot = SpotOf(routines, change.Kind, change.Routine, change.Category, change.Slot, out var problem);

            if (spot is null)
            {
                Add($"instructions[{i}]", problem!);
            }
            else if (!spot.Options.Any(option => option.Enabled && option.Label.Equals(change.Instruction, StringComparison.OrdinalIgnoreCase)))
            {
                Add($"instructions[{i}].instruction",
                    $"The game doesn't offer '{change.Instruction}' for that spot. It offers: {string.Join(", ", spot.Options.Where(option => option.Enabled).Select(option => option.Label))}.");
            }
        }

        foreach (var (move, i) in changes.Moves.Select((move, i) => (move, i)))
        {
            if (SpotOf(routines, move.Kind, move.Routine, move.FromCategory, move.FromSlot, out var from) is null)
            {
                Add($"moves[{i}]", from!);
            }
            else if (SpotOf(routines, move.Kind, move.Routine, move.ToCategory, move.ToSlot, out var to) is null)
            {
                Add($"moves[{i}]", to!);
            }
        }

        return errors;
    }

    // Writes need the manager's control confirmed: a game that didn't say who is responsible is refused like a delegation.
    private static string Delegation(string work, SetPieceResponsible? responsible)
    {
        return responsible?.ManagerControls is null
            ? $"Couldn't confirm who is responsible for the {work}, so nothing was changed. Check get_tactics includeSetPieces."
            : $"The {work} are delegated ({responsible.Person?.Name ?? "someone else"}): take the responsibility back in the game's Set Pieces screen first. Nothing was changed.";
    }

    internal static List<SetPiecePerson>? TakerList(SetPieces state, string kind, string foot)
    {
        var sides = kind switch
        {
            SetPieceKinds.Corners => state.Takers?.Corners,
            SetPieceKinds.FreeKickDirect => state.Takers?.FreeKickDirect,
            SetPieceKinds.FreeKickWide => state.Takers?.FreeKickWide,
            SetPieceKinds.FreeKickLong => state.Takers?.FreeKickLong,
            _ => state.Takers?.ThrowIns
        };

        return foot == Left ? sides?.LeftFoot : sides?.RightFoot;
    }

    internal static RoutineSpot? SpotOf(
        List<SetPieceRoutines> routines, string kind, int routine, int category, int slot, out string? problem)
    {
        problem = null;
        var of = routines.FirstOrDefault(found => found.Kind == kind)?.Routines.FirstOrDefault(found => found.Index == routine);

        if (of is null)
        {
            problem = $"The game has no {kind} routine {routine}.";
            return null;
        }

        var categories = of.Categories.Where(found => found.Type == category).ToList();

        if (categories.Count == 0)
        {
            problem = $"The {kind} routine {routine} has no category {category}. It has: {string.Join(", ", of.Categories.Select(found => found.Type))}.";
            return null;
        }

        var spot = categories.SelectMany(found => found.Spots).FirstOrDefault(found => found.Slot == slot);

        if (spot is null)
        {
            problem = $"Category {category} of the {kind} routine {routine} has no spot {slot}.";
        }

        return spot;
    }

    private sealed class Run(
        ITacticsGameClient reads, ISetPieceEditorGameClient writes, SetPieceEdit edit, bool apply, Dictionary<int, int> indexes,
        CancellationToken cancellationToken)
    {
        // A started write finishes: cancelling is honoured between steps, so a single event is never half sent.
        private static CancellationToken WriteToken => CancellationToken.None;

        private bool _stopped;

        public async Task RunAsync(SetPieceChanges changes, SetPieces state, List<SetPieceRoutines> routines)
        {
            foreach (var change in changes.Assistant)
            {
                await AssistantAsync(change, state);
            }

            foreach (var change in changes.Takers)
            {
                await TakersAsync(change, state);
            }

            if (changes.PenaltyOrder is { } order)
            {
                await PenaltyAsync(order, state);
            }

            foreach (var change in changes.Instructions)
            {
                await InstructionAsync(change, routines);
            }

            foreach (var move in changes.Moves)
            {
                await MoveAsync(move, routines);
            }

            if (_stopped && apply && !edit.Notes.Contains(CancelledNote))
            {
                edit.Notes.Add("The run stopped at the first step that didn't go through: the changes planned after it were not tried. " +
                               "Read get_tactics and plan again.");
            }
        }

        private async Task AssistantAsync(AssistantChange change, SetPieces state)
        {
            var feet = change.Feet == Both ? [Left, Right] : new[] { change.Feet };
            var before = feet.Select(foot => Key(TakerList(state, change.Kind, foot))).ToList();
            var step = Step("Ask assistant", change.Kind, null, change.Feet);

            await DoAsync(step, () => writes.AskAssistantAsync(change.Kind, change.Feet, WriteToken), async () =>
            {
                var now = await reads.GetSetPiecesAsync(cancellationToken);
                return feet.Select(foot => Key(TakerList(now, change.Kind, foot))).SequenceEqual(before)
                    ? "the same takers as before"
                    : null;
            }, unchangedIsDone: true);

            edit.Notes.Add("The assistant fills the list with the players he picks: read it back with get_tactics includeSetPieces.");
        }

        private async Task TakersAsync(TakerListChange change, SetPieces state)
        {
            var target = change.Players.Select(id => indexes[id]).ToList();
            var list = TakerList(state, change.Kind, change.Foot)!.Select(person => person.GameIndex).ToList();
            var subject = $"{change.Kind}, {change.Foot} foot";

            async Task<List<int>> ReadAsync()
            {
                var now = TakerList(await reads.GetSetPiecesAsync(cancellationToken), change.Kind, change.Foot);
                return now?.Select(person => person.GameIndex).ToList() ?? list;
            }

            // New players first, in one add, so a refusal leaves the list as it was; then the ones to drop, from the end and
            // by the places the game holds then; then the order.
            var adds = target.Where(index => !list.Contains(index)).ToList();

            if (adds.Count > 0)
            {
                list.AddRange(adds);
                var expected = list.ToList();

                await DoAsync(Step("Add takers", subject, null, string.Join(", ", change.Players.Where(id => adds.Contains(indexes[id])))),
                    () => writes.AddTakersAsync(change.Kind, change.Foot, adds, WriteToken),
                    () => HoldsAsync(change, expected, exact: false));

                if (!apply)
                {
                    edit.Notes.Add("New takers are added at the end of the list; the removals and moves after the add are planned on that.");
                }
                else if (!_stopped)
                {
                    list = await ReadAsync();
                }
            }

            for (var position = list.Count - 1; position >= 0 && !_stopped; position--)
            {
                if (target.Contains(list[position]))
                {
                    continue;
                }

                var at = position;
                list.RemoveAt(position);
                var expected = list.ToList();

                await DoAsync(Step("Remove taker", subject, $"place {at + 1}", null),
                    () => writes.RemoveTakerAsync(change.Kind, change.Foot, at, WriteToken),
                    () => HoldsAsync(change, expected, exact: true));
            }

            if (apply && !_stopped)
            {
                list = await ReadAsync();
            }

            for (var place = 0; place < target.Count && !_stopped; place++)
            {
                if (list.Count <= place || list[place] == target[place])
                {
                    continue;
                }

                var from = list.IndexOf(target[place]);

                if (from < 0)
                {
                    Fail(Step("Move taker", subject, null, $"place {place + 1}"), "The player isn't in the list the game holds.");
                    break;
                }

                list.RemoveAt(from);
                list.Insert(place, target[place]);
                var expected = list.ToList();
                var names = change.Players[place];

                await DoAsync(Step("Move taker", subject, $"place {from + 1}", $"place {place + 1} (player {names})"),
                    () => writes.MoveTakerAsync(change.Kind, change.Foot, from, place, WriteToken),
                    () => HoldsAsync(change, expected, exact: true));
            }
        }

        // Null when the game's list is the expected one (for an add, holds at least those, in the game's own order of arrival).
        private async Task<string?> HoldsAsync(TakerListChange change, List<int> expected, bool exact)
        {
            var now = TakerList(await reads.GetSetPiecesAsync(cancellationToken), change.Kind, change.Foot)?.Select(person => person.GameIndex).ToList();

            if (now is null)
            {
                return "no list";
            }

            var same = exact ? now.SequenceEqual(expected) : expected.All(now.Contains) && now.Count == expected.Count;
            return same ? null : $"a list of {now.Count} ({string.Join(", ", now)})";
        }

        private async Task PenaltyAsync(List<int> order, SetPieces state)
        {
            var target = order.Select(id => indexes[id]).ToList();
            var list = state.PenaltyTakers!.Select(person => person.GameIndex).ToList();
            var wanted = target.Concat(list.Where(index => !target.Contains(index))).ToList();

            for (var place = 0; place < wanted.Count && !_stopped; place++)
            {
                if (list[place] == wanted[place])
                {
                    continue;
                }

                var from = list.IndexOf(wanted[place]);
                list.RemoveAt(from);
                list.Insert(place, wanted[place]);
                var expected = list.ToList();

                await DoAsync(Step("Move penalty taker", "penalties", $"place {from + 1}", $"place {place + 1}"),
                    () => writes.MovePenaltyTakerAsync(from, place, WriteToken),
                    async () =>
                    {
                        var now = (await reads.GetSetPiecesAsync(cancellationToken)).PenaltyTakers?.Select(person => person.GameIndex).ToList();
                        return now is not null && now.SequenceEqual(expected) ? null : $"another order ({string.Join(", ", now ?? [])})";
                    });
            }
        }

        private async Task InstructionAsync(InstructionChange change, List<SetPieceRoutines> routines)
        {
            var spot = SpotOf(routines, change.Kind, change.Routine, change.Category, change.Slot, out _)!;
            var label = spot.Options.First(option => option.Enabled && option.Label.Equals(change.Instruction, StringComparison.OrdinalIgnoreCase)).Label;

            if (spot.Instruction == label)
            {
                edit.Notes.Add($"{change.Kind} routine {change.Routine}, category {change.Category} spot {change.Slot} already has '{label}': left as it is.");
                return;
            }

            await DoAsync(Step("Spot instruction", $"{change.Kind} routine {change.Routine}, category {change.Category} spot {change.Slot}", spot.Instruction, label),
                () => writes.SetInstructionAsync(change.Kind, change.Routine, change.Category, change.Slot, label, WriteToken),
                async () =>
                {
                    var now = SpotOf(await reads.GetSetPieceRoutinesAsync([change.Kind], cancellationToken), change.Kind, change.Routine, change.Category, change.Slot, out _);
                    return now?.Instruction == label ? null : now?.Instruction ?? "none";
                });
        }

        private async Task MoveAsync(SpotMove move, List<SetPieceRoutines> routines)
        {
            var from = SpotOf(routines, move.Kind, move.Routine, move.FromCategory, move.FromSlot, out _)!;
            var routine = routines.First(found => found.Kind == move.Kind).Routines.First(found => found.Index == move.Routine);
            var sizes = routine.Categories.GroupBy(category => category.Type).ToDictionary(group => group.Key, group => group.Sum(category => category.Spots.Count));
            var order = routine.Categories.Where(category => category.Type == move.FromCategory).SelectMany(category => category.Spots).Select(spot => spot.InstructionId).ToList();

            await DoAsync(
                Step("Move spot", $"{move.Kind} routine {move.Routine}",
                    $"category {move.FromCategory} spot {move.FromSlot} ({from.Instruction})", $"category {move.ToCategory} (onto spot {move.ToSlot})"),
                () => writes.MoveSpotAsync(move.Kind, move.Routine, move.FromCategory, move.FromSlot, move.ToCategory, move.ToSlot, WriteToken),
                async () =>
                {
                    var now = (await reads.GetSetPieceRoutinesAsync([move.Kind], cancellationToken))
                        .FirstOrDefault()?.Routines.FirstOrDefault(found => found.Index == move.Routine);

                    if (now is null)
                    {
                        return "no routine";
                    }

                    int Size(int type) => now.Categories.Where(category => category.Type == type).Sum(category => category.Spots.Count);

                    if (move.FromCategory == move.ToCategory)
                    {
                        var after = now.Categories.Where(category => category.Type == move.FromCategory).SelectMany(category => category.Spots).Select(spot => spot.InstructionId).ToList();
                        return after.SequenceEqual(order) ? "the same order" : null;
                    }

                    return Size(move.FromCategory) == sizes[move.FromCategory] - 1 && Size(move.ToCategory) == sizes.GetValueOrDefault(move.ToCategory) + 1
                        ? null
                        : $"{Size(move.FromCategory)} spots in category {move.FromCategory} and {Size(move.ToCategory)} in {move.ToCategory}";
                });

            edit.Notes.Add("A spot moved to another category lands among that category's ranks (the game picks where) and the players follow the " +
                           "categories' rankings: read the routine back with get_tactics.");
        }

        // One write: sent, then the game is read until it shows the change (the step is Done) or it doesn't (Failed).
        private async Task DoAsync(TacticEditStep step, Func<Task> send, Func<Task<string?>> verify, bool unchangedIsDone = false)
        {
            edit.Steps.Add(step);

            if (apply && !_stopped && cancellationToken.IsCancellationRequested)
            {
                if (!edit.AnyWritten)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                _stopped = true;

                if (!edit.Notes.Contains(CancelledNote))
                {
                    edit.Notes.Add(CancelledNote);
                }
            }

            if (_stopped)
            {
                step.Status = EditStepStatus.Skipped;
                return;
            }

            if (!apply)
            {
                step.Status = EditStepStatus.Planned;
                return;
            }

            try
            {
                await send();
                string? held = null;

                for (var check = 0; check < SettleChecks; check++)
                {
                    await Task.Delay(SettlePoll, CancellationToken.None);
                    held = await verify();

                    if (held is null)
                    {
                        break;
                    }
                }

                step.Status = held is null || unchangedIsDone ? EditStepStatus.Done : EditStepStatus.Failed;

                if (held is not null)
                {
                    // An assistant's pick can be what the list already held: sent, so not a failure, but worth saying.
                    step.Detail = unchangedIsDone ? $"Sent; the game holds {held}." : $"The game holds {held} instead.";
                }
            }
            catch (Exception exception) when (exception is GameRejectedException or GameUnavailableException)
            {
                step.Status = exception is GameRejectedException ? EditStepStatus.Failed : EditStepStatus.Unknown;
                step.Detail = exception.Message;
            }

            _stopped |= step.Status is EditStepStatus.Failed or EditStepStatus.Unknown;
        }

        private void Fail(TacticEditStep step, string problem)
        {
            step.Status = EditStepStatus.Failed;
            step.Detail = problem;
            edit.Steps.Add(step);
            _stopped = true;
        }

        private static string Key(List<SetPiecePerson>? list)
        {
            return list is null ? "-" : string.Join(",", list.Select(person => person.GameIndex));
        }

        private static TacticEditStep Step(string action, string? subject, string? from, string? to)
        {
            return new TacticEditStep { Action = action, Subject = subject, From = from, To = to };
        }
    }
}
