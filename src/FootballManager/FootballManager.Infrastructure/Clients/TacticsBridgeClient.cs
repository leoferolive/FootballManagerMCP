using System.Globalization;
using System.Text.Json;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Domain.Tactics;
using FootballManager.Domain.Tactics.Editing;
using FootballManager.Domain.Tactics.Effectiveness;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos;
using FootballManager.Infrastructure.Dtos.Tactics;
using FootballManager.Infrastructure.Dtos.Tactics.Effectiveness;
using FootballManager.Infrastructure.Mappings;
using Mapster;

namespace FootballManager.Infrastructure.Clients;

// Reads the user's tactics through the MCPFM plugin, the way the game's tactics and tactical effectiveness screens do.
// Nothing in the game is switched or changed: the inactive slots are read through their effectiveness screens.
internal sealed class TacticsBridgeClient(
    GameBridge bridge, GameVocabulary vocabulary, TeamInstructionReader teamInstructionReader) : ITacticsGameClient
{
    private const int SlotCount = 3;
    private const int LineupSize = 11;

    public async Task<TeamTactics> GetTacticsAsync(int? slot = null, CancellationToken cancellationToken = default)
    {
        var overview = await bridge.GetRecordAsync<BridgeTacticOverviewDto>(
            OnTactic().Props(TacticConstants.Overview), cancellationToken);

        var settings = overview.Values;

        // The active tactic is read in full only when it's wanted: with no slot named, or the slot named is the active one.
        // Otherwise the slot asked for is all that's evaluated, besides the active lineup's positions, which are cheap and
        // what the other slots' labels are decoded by.
        var wantsActive = slot is null || settings.CurrentSlot == slot - 1;

        var keys = vocabulary.KeysAsync(cancellationToken);
        var team = bridge.GetRecordAsync<BridgeHumanDto>(
            BridgeQuery.FromHuman().Props([GameConstants.TeamName]), cancellationToken);
        var inPossessionFormation = wantsActive ? FormationAsync(inPossession: true, cancellationToken) : null;
        var outOfPossessionFormation = wantsActive ? FormationAsync(inPossession: false, cancellationToken) : null;
        var instructions = wantsActive ? TeamInstructionsAsync(settings, cancellationToken) : null;
        var lineup = wantsActive ? LineupAsync(cancellationToken) : null;
        var activePositions = wantsActive ? null : ActivePositionsAsync(cancellationToken);
        var slots = SlotsAsync(settings, slot, cancellationToken);

        await Task.WhenAll(new Task?[] { keys, team, inPossessionFormation, outOfPossessionFormation, instructions, lineup, activePositions, slots }
            .OfType<Task>());

        var names = await keys;
        var lineupPositions = lineup is null ? null : await lineup;
        var read = await slots;
        var actual = lineupPositions is null
            ? await activePositions!
            : lineupPositions.ToDictionary(position => position.Index, position => position.InPossession.Position);

        ActiveTactic? active = null;

        if (wantsActive)
        {
            var withBall = await inPossessionFormation!;
            var withoutBall = await outOfPossessionFormation!;
            var style = settings.Style is null ? null : Unwrap(settings.Style);

            active = new ActiveTactic
            {
                InPossessionFormation = withBall.Name,
                OutOfPossessionFormation = withoutBall.Name,
                InPossessionFormationKey = Key(names.Formations, withBall.Id),
                OutOfPossessionFormationKey = Key(names.Formations, withoutBall.Id),
                Mentality = settings.Mentality,
                MentalityKey = Key(names.Mentalities, settings.MentalityId),
                Style = style?.DisplayValue,
                StyleKey = Key(names.Styles, style?.PropertyValue),
                TeamInstructions = await instructions!,
                Lineup = lineupPositions!
            };
        }

        return new TeamTactics
        {
            TeamName = (await team).Values.TeamName ?? string.Empty,
            Slots = ResolvePositions(read.Slots, read.ActiveLabels, actual),
            Active = active,
            RecommendedStyles = RecommendedStyles(settings, names.Styles),
            Warnings = read.Warnings
        };
    }

    public async Task<SetPieces> GetSetPiecesAsync(CancellationToken cancellationToken = default)
    {
        var captains = bridge.GetRecordAsync<BridgeCaptainsDto>(
            BridgeQuery.FromHuman()
                .Base(TacticConstants.TeamPath)
                .WithHumanAndTeam()
                .Props([TacticConstants.CaptainName, TacticConstants.CaptainId, TacticConstants.ViceCaptainName, TacticConstants.ViceCaptainId]),
            cancellationToken);
        var responsibility = bridge.GetRecordAsync<BridgeSetPieceResponsibilityDto>(
            OnTactic().Props([
                TacticConstants.ManagerResponsibleForSetPieces, TacticConstants.ManagerControlsSetPieceTakers,
                TacticConstants.SetPieceTakersResponsibleName
            ]),
            cancellationToken);

        await Task.WhenAll(captains, responsibility);

        var team = (await captains).Values;
        var staff = (await responsibility).Values;

        // The game sends the responsibility only while its set pieces screen is open: all three are then null.
        var unanswered = staff.ManagerResponsible is null && staff.ManagerControlsTakers is null;

        return new SetPieces
        {
            Captain = Player(team.CaptainId, team.CaptainName),
            ViceCaptain = Player(team.ViceCaptainId, team.ViceCaptainName),
            ManagerResponsible = staff.ManagerResponsible,
            ManagerControlsTakers = staff.ManagerControlsTakers,
            ResponsiblePerson = staff.ResponsiblePerson,
            Warnings = unanswered ? [SetPiecesUnavailable] : []
        };
    }

    public const string SetPiecesUnavailable =
        "set piece responsibility unavailable: the game sends who is responsible for set pieces only while its set pieces " +
        "screen is open (Tactics > Set Pieces), and it wasn't. Open it and ask again; the captains don't need it.";

    private static SetPiecePlayer? Player(int? id, string? name)
    {
        return id is { } value && name is not null ? new SetPiecePlayer(value, name) : null;
    }

    public async Task<RoleFit> GetRoleFitAsync(PitchPosition position, bool inPossession, CancellationToken cancellationToken = default)
    {
        var squad = await bridge.GetListAsync<BridgeRoleFitPlayerDto>(
            BridgeQuery.FromHuman()
                .List(TacticConstants.SquadPath)
                .Context(TacticConstants.PositionMask, PositionMasks.Of(position))
                .Context(TacticConstants.InPossession, inPossession)
                .WithHumanAndTeam()
                .Props([GameConstants.UniqueId, GameConstants.Name, TacticConstants.RoleTable]),
            cancellationToken,
            gapsExpected: true);

        // One rating per player and role. The game is asked about a player by their index in the squad list.
        var roles = squad.Items
            .SelectMany((player, index) => (player.Values.Roles ?? []).Select(row => (Player: player.Values, Index: index, Row: row)))
            .Where(rating => rating.Row.TacticsRoleId is not null)
            .GroupBy(rating => rating.Row.TacticsRoleId!.Value)
            .ToList();

        var keyAttributes = await Task.WhenAll(
            roles.Select(role => KeyAttributesAsync(role.Key, inPossession, role.First().Index, cancellationToken)));
        var names = (await vocabulary.KeysAsync(cancellationToken)).Roles(inPossession);

        return new RoleFit
        {
            Position = position,
            InPossession = inPossession,
            Roles = roles.Select((role, i) => new RoleCandidates
            {
                Key = names.GetValueOrDefault(role.Key),
                Role = role.First().Row.TacticsRoleName ?? string.Empty,
                ShortName = role.First().Row.ShortName,
                KeyAttributes = keyAttributes[i],
                Players = role
                    .Select(rating => (rating.Player, Rating: rating.Row.CurrentAbilityStars.Adapt<Rating?>()))
                    .Where(rating => rating.Rating is not null)
                    .Select(rating => new PlayerRoleRating
                    {
                        PlayerId = rating.Player.Id ?? 0,
                        Name = rating.Player.Name ?? string.Empty,
                        Rating = rating.Rating!
                    })
                    .ToList()
            }).ToList()
        };
    }

    // The active tactic, with the user's manager and team as contexts like the game's own screens.
    private static BridgeQuery OnTactic()
    {
        return BridgeQuery.OnActiveTactic();
    }

    private async Task<BridgeFormationDto> FormationAsync(bool inPossession, CancellationToken cancellationToken)
    {
        var formation = await bridge.GetRecordAsync<BridgeFormationDto>(
            OnTactic()
                .Context(TacticConstants.InPossession, inPossession)
                .Props([TacticConstants.FormationName, TacticConstants.Formation]),
            cancellationToken);

        return formation.Values;
    }

    // Every team instruction by the keys tactic edits take. The game only has their catalog once its tactics screen has
    // been opened; until then, the main ones by the game's property names.
    private async Task<Dictionary<string, string?>> TeamInstructionsAsync(
        BridgeTacticOverviewDto settings, CancellationToken cancellationToken)
    {
        try
        {
            var instructions = await teamInstructionReader.ReadAsync(cancellationToken);
            return instructions.ToDictionary(instruction => instruction.Key, instruction => instruction.Current);
        }
        catch (GameUnavailableException) when (!cancellationToken.IsCancellationRequested)
        {
            return await PlainTeamInstructionsAsync(settings, cancellationToken);
        }
    }

    // Without the tactics screen's catalog (it exists only once the screen has been opened) the instructions are the
    // overview's eleven main ones, named by the game's property names: not always a key set_tactic accepts (a style's
    // "...None" reset, say), which only the catalog can map. They are right again once the screen has been opened.
    private async Task<Dictionary<string, string?>> PlainTeamInstructionsAsync(
        BridgeTacticOverviewDto settings, CancellationToken cancellationToken)
    {
        var chosen = settings.TeamInstructions
            .Where(instruction => instruction.Value.ValueKind == JsonValueKind.Number && instruction.Value.TryGetUInt64(out _))
            .ToDictionary(instruction => instruction.Key, instruction => instruction.Value.GetUInt64());

        var names = await bridge.GetNamesAsync(chosen.Values, cancellationToken);

        return chosen.ToDictionary(
            instruction => instruction.Key,
            instruction => names.GetValueOrDefault(instruction.Value.ToString(CultureInfo.InvariantCulture)));
    }

    // The game recommends styles by id; each comes with its English key (what set_tactic takes) and its label. A style
    // the game doesn't give a key for can't be set, so it isn't listed.
    internal static List<TacticOption> RecommendedStyles(BridgeTacticOverviewDto settings, IReadOnlyDictionary<long, string> keys)
    {
        var labels = (settings.StyleOptions ?? [])
            .Select(Unwrap)
            .Where(style => style.PropertyValue is not null && style.DisplayValue is not null)
            .DistinctBy(style => style.PropertyValue)
            .ToDictionary(style => style.PropertyValue!.Value, style => style.DisplayValue!);

        return (settings.RecommendedStyles ?? [])
            .Where(keys.ContainsKey)
            .Select(id => new TacticOption(keys[id], labels.GetValueOrDefault(id)))
            .ToList();
    }

    // The game labels every slot's positions in its display language; the active tactic's lineup has them as masks. That
    // gives the active slot's code outright, and the vocabulary to read the other slots' labels by. The active slot's
    // labels are read even when it isn't among the slots asked for.
    private static List<TacticSlot> ResolvePositions(
        List<TacticSlot> slots, List<SlotPosition> activeLabels, IReadOnlyDictionary<int, TacticalPosition?> actual)
    {
        var decoder = new SlotLabelDecoder(activeLabels.Select(position => (position.InPossession, actual.GetValueOrDefault(position.Index))));

        foreach (var slot in slots)
        {
            foreach (var position in slot.Lineup)
            {
                position.Position = slot.IsActive ? actual.GetValueOrDefault(position.Index) : decoder.Decode(position.InPossession);
                position.PositionInferred = !slot.IsActive && position.Position is not null;
            }
        }

        return slots;
    }

    // Just the active lineup's positions, with the ball: one read, none of the role tables.
    private async Task<Dictionary<int, TacticalPosition?>> ActivePositionsAsync(CancellationToken cancellationToken)
    {
        var withBall = await LineupPhaseAsync(inPossession: true, cancellationToken);

        return withBall.Items
            .Select((item, index) => (index, position: item.Values.Position is { } mask ? PositionMasks.ToPosition(mask) : null))
            .ToDictionary(item => item.index, item => item.position);
    }

    private async Task<List<LineupPosition>> LineupAsync(CancellationToken cancellationToken)
    {
        var keys = vocabulary.KeysAsync(cancellationToken);
        var inPossession = LineupPhaseAsync(inPossession: true, cancellationToken);
        var outOfPossession = LineupPhaseAsync(inPossession: false, cancellationToken);

        await Task.WhenAll(keys, inPossession, outOfPossession);

        // Both answer in lineup order, one row per slot index.
        var names = await keys;
        var withBall = (await inPossession).Items;
        var withoutBall = (await outOfPossession).Items;

        var positions = Enumerable.Range(0, Math.Min(withBall.Count, withoutBall.Count)).Select(async index =>
        {
            var inPossessionAssignment = AssignmentAsync(index, true, withBall[index].Values, names, cancellationToken);
            var outOfPossessionAssignment = AssignmentAsync(index, false, withoutBall[index].Values, names, cancellationToken);

            return new LineupPosition
            {
                Index = index,
                PlayerId = withBall[index].Values.PlayerId,
                PlayerName = withBall[index].Values.PlayerName,
                InPossession = await inPossessionAssignment,
                OutOfPossession = await outOfPossessionAssignment
            };
        });

        return (await Task.WhenAll(positions)).ToList();
    }

    private Task<BridgeListDto<BridgeLineupSlotDto>> LineupPhaseAsync(bool inPossession, CancellationToken cancellationToken)
    {
        return bridge.GetListAsync<BridgeLineupSlotDto>(
            OnTactic()
                .Context(TacticConstants.InPossession, inPossession)
                .Each(TacticConstants.TeamSelectionIndex, 0, LineupSize - 1)
                .Props([
                    TacticConstants.LineupPlayerId, TacticConstants.LineupPlayerName, TacticConstants.PositionValue,
                    TacticConstants.RoleValue, TacticConstants.LineupRoleRating
                ]),
            cancellationToken);
    }

    // The slot's role is only a mask; its name comes from the player's role table at the slot's position, which also
    // rates them in every other role available there.
    private async Task<PositionAssignment> AssignmentAsync(
        int index, bool inPossession, BridgeLineupSlotDto slot, TacticKeys names, CancellationToken cancellationToken)
    {
        List<BridgeRoleRowDto> roles = [];

        if (slot.PlayerId is not null && slot.Position is { } position)
        {
            var table = await bridge.GetRecordAsync<BridgeLineupRoleTableDto>(
                OnTactic()
                    .Context(TacticConstants.TeamSelectionIndex, index)
                    .Context(TacticConstants.PositionMask, PositionMasks.WithoutSide(position))
                    .Context(TacticConstants.InPossession, inPossession)
                    .Props([TacticConstants.LineupRoleTable]),
                cancellationToken);

            roles = table.Values.Roles ?? [];
        }

        var current = roles.FirstOrDefault(role => role.TacticsRoleId == slot.Role);
        var keys = names.Roles(inPossession);

        return new PositionAssignment
        {
            Position = slot.Position is { } mask ? PositionMasks.ToPosition(mask) : null,
            RoleKey = slot.Role is { } role ? keys.GetValueOrDefault(role) : null,
            Role = current?.TacticsRoleName,
            RoleShortName = current?.ShortName,
            Rating = slot.Rating.Adapt<Rating?>(),
            RoleOptions = roles.BuildAdapter().AddParameters(MappingConfig.RoleKeysParameter, keys).AdaptToType<List<RoleRating>>()
        };
    }

    // With a slot named, only that slot's effectiveness and players are evaluated. Its positions are read in one fan-out
    // with the active slot's (and any slot between them, which costs nothing to list), whose labels calibrate the
    // decoding of the others. If the game hasn't listed the active slot's positions because that slot was never
    // evaluated, its effectiveness is read once and the positions again.
    private async Task<SlotsRead> SlotsAsync(BridgeTacticOverviewDto settings, int? only, CancellationToken cancellationToken)
    {
        string?[] names = [settings.Slot1Name, settings.Slot2Name, settings.Slot3Name];
        bool?[] valid = [settings.Slot1Valid, settings.Slot2Valid, settings.Slot3Valid];
        var indexes = Enumerable.Range(0, SlotCount).Where(index => valid[index] == true && (only is null || index == only - 1)).ToList();

        var active = settings.CurrentSlot is { } current && current is >= 0 and < SlotCount && valid[current] == true ? current : (int?)null;
        var (first, last) = only is null || indexes.Count == 0 ? (0, SlotCount - 1) : (indexes[0], indexes[0]);
        var (positionsFirst, positionsLast) = only is null || indexes.Count == 0
            ? (0, SlotCount - 1)
            : (Math.Min(first, active ?? first), Math.Max(last, active ?? last));

        if (indexes.Count == 0 && only is not null)
        {
            return new SlotsRead([], [], []);
        }

        var effectiveness = bridge.GetListAsync<BridgeSlotEffectivenessDto>(
            OnTactic().Context(TacticConstants.ComparisonPeriod, TacticConstants.NoComparison).Each(TacticConstants.TacticIndex, first, last).Props(TacticConstants.SlotEffectivenessParts),
            cancellationToken,
            gapsExpected: true);

        // The game lists a slot's positions for a given player; any squad player will do.
        var positions = bridge.GetListAsync<BridgeSlotPositionsDto>(
            BridgeQuery.FromHuman()
                .List(TacticConstants.SquadPath)
                .Index(0)
                .Ref(TacticConstants.HumanTeam, TacticConstants.TeamPath)
                .Each(TacticConstants.TacticIndex, positionsFirst, positionsLast)
                .WithHumanAndTeam()
                .Props([TacticConstants.SlotPositions]),
            cancellationToken);

        var players = indexes.ToDictionary(index => index, index => SlotPlayersAsync(index, cancellationToken));

        await Task.WhenAll([effectiveness, positions, .. players.Values]);

        // Since FM27 27.2.0 the game may never send a slot's effectiveness or players (see #154): that is not a failure
        // of the read, the lineup, roles and instructions are still the answer.
        var unavailable = false;

        var slots = indexes.Select(index =>
        {
            var slotEffectiveness = effectiveness.Result.Items[index - first].Values;
            var slotPlayers = players[index].Result;
            var read = Answered(slotEffectiveness);
            unavailable |= !read || slotPlayers is null;

            return new TacticSlot
            {
                Slot = index + 1,
                Name = names[index] ?? string.Empty,
                IsActive = settings.CurrentSlot == index,
                Effectiveness = read ? slotEffectiveness.Adapt<TacticalEffectiveness>() : null,
                Lineup = SlotLineup(positions.Result.Items[index - positionsFirst].Values, slotPlayers ?? new BridgeListDto<BridgeSlotPlayerDto>())
            };
        }).ToList();

        var activeLabels = slots.FirstOrDefault(slot => slot.IsActive)?.Lineup;

        if (activeLabels is null && active is { } activeIndex)
        {
            activeLabels = SlotLineup(positions.Result.Items[activeIndex - positionsFirst].Values, new BridgeListDto<BridgeSlotPlayerDto>());

            if (activeLabels.All(position => position.InPossession is null))
            {
                activeLabels = await ActiveLabelsAfterEvaluationAsync(activeIndex, cancellationToken);
            }
        }

        activeLabels ??= [];

        List<string> warnings = unavailable ? [EffectivenessUnavailable] : [];

        return new SlotsRead(slots, activeLabels, warnings);
    }

    public const string EffectivenessUnavailable =
        "effectiveness unavailable: the game didn't send the tactical effectiveness (and the players' ratings in it) of the slots. " +
        "FM27 27.2.0 never sends it, even with the tactics screen and its effectiveness tab open (#154); don't quote one. " +
        "The lineup, roles and instructions are read as usual.";

    // The game sends its overall rating whenever it sends the effectiveness at all.
    private static bool Answered(BridgeSlotEffectivenessDto effectiveness)
    {
        return effectiveness.Overall is not null || effectiveness.PlayerAbility is not null || effectiveness.PlayerBuyIn is not null
            || effectiveness.TacticalUnderstanding is not null || effectiveness.NextMatch is not null || effectiveness.StatusFlags.Count > 0;
    }

    private async Task<List<SlotPosition>> ActiveLabelsAfterEvaluationAsync(int active, CancellationToken cancellationToken)
    {
        await bridge.GetListAsync<BridgeSlotEffectivenessDto>(
            OnTactic().Context(TacticConstants.ComparisonPeriod, TacticConstants.NoComparison).Each(TacticConstants.TacticIndex, active, active).Props(TacticConstants.SlotEffectivenessParts),
            cancellationToken,
            gapsExpected: true);

        var positions = await bridge.GetListAsync<BridgeSlotPositionsDto>(
            BridgeQuery.FromHuman()
                .List(TacticConstants.SquadPath)
                .Index(0)
                .Ref(TacticConstants.HumanTeam, TacticConstants.TeamPath)
                .Each(TacticConstants.TacticIndex, active, active)
                .WithHumanAndTeam()
                .Props([TacticConstants.SlotPositions]),
            cancellationToken);

        return SlotLineup(positions.Items[0].Values, new BridgeListDto<BridgeSlotPlayerDto>());
    }

    private sealed record SlotsRead(List<TacticSlot> Slots, List<SlotPosition> ActiveLabels, List<string> Warnings);

    // Null when the game doesn't send the list (27.2.0 may leave it out): the slot then has no ratings of its players.
    private async Task<BridgeListDto<BridgeSlotPlayerDto>?> SlotPlayersAsync(int slot, CancellationToken cancellationToken)
    {
        try
        {
            return await SlotPlayersReadAsync(slot, cancellationToken);
        }
        catch (GameUnavailableException exception) when (!cancellationToken.IsCancellationRequested)
        {
            bridge.Warn($"The game didn't send the players of tactic slot {slot + 1}: {exception.Message}");
            return null;
        }
    }

    private Task<BridgeListDto<BridgeSlotPlayerDto>> SlotPlayersReadAsync(int slot, CancellationToken cancellationToken)
    {
        return bridge.GetListAsync<BridgeSlotPlayerDto>(
            BridgeQuery.FromHuman()
                .List(TacticConstants.SlotPlayers)
                .Context(TacticConstants.TacticFlag, true)
                .Context(TacticConstants.TacticIndex, slot)
                .Context(TacticConstants.ComparisonPeriod, TacticConstants.NoComparison)
                .WithHumanAndTeam()
                .Props([TacticConstants.SlotPlayerId, TacticConstants.SlotPlayerName, TacticConstants.SlotPlayerEffectiveness]),
            cancellationToken);
    }

    // The players come in lineup order; the labels are keyed by slot index, the player's own slot listed twice.
    internal static List<SlotPosition> SlotLineup(BridgeSlotPositionsDto positions, BridgeListDto<BridgeSlotPlayerDto> players)
    {
        var labels = (positions.Positions ?? [])
            .Select(Unwrap)
            .Where(position => position.PropertyValue is not null)
            .GroupBy(position => (int)position.PropertyValue!.Value)
            .ToDictionary(group => group.Key, group => group.First().DisplayValue);

        return Enumerable.Range(0, LineupSize).Select(index =>
        {
            var position = index < players.Items.Count ? players.Items[index].Values.Adapt<SlotPosition>() : new SlotPosition();
            position.Index = index;
            position.InPossession = labels.GetValueOrDefault(index);
            return position;
        }).ToList();
    }

    // The game's tactic lookups for one role list its key attributes with a player's values; any player will do.
    private async Task<List<string>> KeyAttributesAsync(
        ulong role, bool inPossession, int playerIndex, CancellationToken cancellationToken)
    {
        var answer = await bridge.GetListAsync<BridgeKeyAttributesDto>(
            OnTactic()
                .List(TacticConstants.SquadPath)
                .Index(playerIndex)
                .ItemAs(TacticConstants.Person)
                .Context(TacticConstants.RoleMask, role)
                .Context(TacticConstants.InPossession, inPossession)
                .Props([TacticConstants.KeyAttributesForRole]),
            cancellationToken);

        return answer.Items.FirstOrDefault()?.Values.Attributes?
            .Select(attribute => attribute.DisplayValue)
            .OfType<string>()
            .ToList() ?? [];
    }

    private static BridgeOptionDto Unwrap(BridgeOptionDto option)
    {
        return option.RowData ?? option;
    }

    private static string? Key(IReadOnlyDictionary<long, string> names, long? id)
    {
        return id is { } value ? names.GetValueOrDefault(value) : null;
    }
}
