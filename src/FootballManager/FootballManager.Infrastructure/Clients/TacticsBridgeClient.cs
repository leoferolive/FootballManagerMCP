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
using FootballManager.Infrastructure.Dtos.Tactics.Editing;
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
        var bench = wantsActive ? Attempt("bench", () => BenchAsync(cancellationToken), cancellationToken) : null;

        await Task.WhenAll(new Task?[] { keys, team, inPossessionFormation, outOfPossessionFormation, instructions, lineup, activePositions, slots, bench }
            .OfType<Task>());

        var names = await keys;
        (List<LineupPosition> Positions, bool PlayerUnanswered)? lineupRead = lineup is null ? null : await lineup;
        var lineupPositions = lineupRead?.Positions;
        var read = await slots;
        var actual = lineupPositions is null
            ? await activePositions!
            : lineupPositions.ToDictionary(position => position.Index, position => position.InPossession.Position);

        ActiveTactic? active = null;
        var warnings = read.Warnings;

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
                Lineup = lineupPositions!,
                NoLineupSelected = !lineupRead!.Value.PlayerUnanswered && lineupPositions!.Count > 0 && lineupPositions.All(position => position.PlayerId is null),
                Bench = (await bench!).Value
            };

            warnings = [.. warnings];

            if (active.NoLineupSelected)
            {
                warnings.Add(NoLineupSelectedWarning);
            }
            else if (lineupRead!.Value.PlayerUnanswered && lineupPositions!.All(position => position.PlayerId is null))
            {
                warnings.Add(LineupPlayersUnavailable);
            }

            if ((await bench!).Failure is { } failure)
            {
                warnings.Add(failure);
            }
            else if (active.Bench is { Count: 0 })
            {
                warnings.Add(EmptyBenchWarning);
            }
        }

        return new TeamTactics
        {
            TeamName = (await team).Values.TeamName ?? string.Empty,
            Slots = ResolvePositions(read.Slots, read.ActiveLabels, actual),
            Active = active,
            RecommendedStyles = RecommendedStyles(settings, names.Styles),
            Warnings = warnings
        };
    }

    // The matchday squad's bench places (selection index 11 on), each with the first-team player the game holds there.
    // An empty list when no place has a player.
    private async Task<List<BenchPlace>> BenchAsync(CancellationToken cancellationToken)
    {
        var selection = bridge.GetRecordAsync<BridgeSelectionDto>(
            OnTactic()
                .Context(TacticConstants.InPossession, true)
                .Context(TacticConstants.TeamSelectionIndex, 0L)
                .Props([TacticConstants.SelectionDropdown]),
            cancellationToken);

        // A dropdown the game left out is unknown, not an empty bench.
        var rows = (await selection).Values.Rows
            ?? throw new GameUnavailableException("the game didn't send the matchday squad's places.");

        var places = rows
            .Select(row => row.RowData)
            .OfType<BridgeSelectionPlaceDto>()
            .Where(place => place.Index >= TacticConstants.FirstBenchIndex)
            .OrderBy(place => place.Index)
            .ToList();

        if (places.All(place => place.Player?.Index is null))
        {
            return [];
        }

        // The squad by database index, which is how the places name their players.
        var squad = await bridge.GetSquadAsync<BridgePersonNameDto>([GameConstants.Name, GameConstants.UniqueId], cancellationToken);
        var byDatabaseIndex = squad.Items
            .Where(player => player.Source?.Index is not null)
            .GroupBy(player => player.Source!.Index!.Value)
            .ToDictionary(group => group.Key, group => group.First().Values);

        // A squad that came back empty is a read that failed, not a team of nobody.
        if (byDatabaseIndex.Count == 0)
        {
            throw new GameUnavailableException("the squad read returned no players to name the bench's places.");
        }

        // An occupied place whose player the squad lists, but whose identity reads are unanswered, is unavailable data.
        if (places.Any(place => place.Player?.Index is { } index
            && byDatabaseIndex.TryGetValue(index, out var known) && (known.UniqueId is null || known.Name is null)))
        {
            throw new GameUnavailableException("a bench place holds a player whose name or id the game didn't answer.");
        }

        // A place held by someone the first-team squad doesn't list (a youth player, say) keeps its index and says why it
        // has no name; the game's /player read only goes by position in the squad, so he can't be looked up another way.
        return places
            .Select(place => place.Player?.Index is not { } index
                ? new BenchPlace { Index = place.Index!.Value }
                : byDatabaseIndex.TryGetValue(index, out var player)
                    ? new BenchPlace { Index = place.Index!.Value, PlayerId = player.UniqueId, PlayerName = player.Name }
                    : new BenchPlace { Index = place.Index!.Value, Note = NotInSquadNote })
            .ToList();
    }

    // The captains, who is responsible for set pieces, the penalty takers and the takers of every other set piece. Six reads,
    // made together: the captains; the tactic's set-piece record for responsibility and penalties; its takers for each side
    // of the pitch (one read each, fanned out over the five kinds of set piece); and the squad and the user's manager, which
    // give the game's person references their names. A read that fails is a warning and the rest is still returned; only
    // when every read fails is the game unavailable.
    public async Task<SetPieces> GetSetPiecesAsync(CancellationToken cancellationToken = default)
    {
        var captains = Attempt("captains", () => ReadCaptainsAsync(cancellationToken), cancellationToken);
        var admin = Attempt("responsibility and penalty takers", () => ReadSetPieceAdminAsync(cancellationToken), cancellationToken);
        var left = Attempt("takers (left foot)", () => ReadTakersAsync(0, cancellationToken), cancellationToken);
        var right = Attempt("takers (right foot)", () => ReadTakersAsync(1, cancellationToken), cancellationToken);
        var people = Attempt("names of the takers", () => ReadPeopleAsync(cancellationToken), cancellationToken);

        await Task.WhenAll(captains, admin, left, right, people);

        string?[] failed = [captains.Result.Failure, admin.Result.Failure, left.Result.Failure, right.Result.Failure, people.Result.Failure];
        var warnings = failed.OfType<string>().ToList();

        if (warnings.Count == failed.Length)
        {
            throw new GameUnavailableException(warnings[0]);
        }

        var known = people.Result.Value ?? new Dictionary<int, SetPiecePerson>();
        var unnamed = new HashSet<int>();

        SetPiecePerson? Resolve(BridgeReferenceDto? reference)
        {
            if (reference?.Index is not { } index)
            {
                return null;
            }

            if (known.TryGetValue(index, out var person))
            {
                return person;
            }

            unnamed.Add(index);
            return new SetPiecePerson(index);
        }

        var (captain, viceCaptain) = captains.Result.Value;

        if (captains.Result.Failure is null && (captain is null || viceCaptain is null))
        {
            warnings.Add(CaptainsUnavailable);
        }

        var setPieces = new SetPieces { Captain = captain, ViceCaptain = viceCaptain };

        if (admin.Result.Value is { } record)
        {
            setPieces.Responsibility = record.Responsibility is { } responsibility
                ? new SetPieceResponsibility
                {
                    Takers = Responsible(responsibility.ManagerControlsTakers, responsibility.TakersPerson, Resolve),
                    Personnel = Responsible(responsibility.ManagerControlsPersonnel, responsibility.PersonnelPerson, Resolve),
                    Tactic = Responsible(responsibility.ManagerControlsTactic, responsibility.TacticPerson, Resolve)
                }
                : null;
            setPieces.PenaltyTakers = record.PenaltyTakers is { } penalties ? Ordered(penalties, Resolve) : null;

            if (record.Responsibility is null)
            {
                warnings.Add(ResponsibilityUnavailable);
            }

            if (record.PenaltyTakers is null)
            {
                warnings.Add(PenaltyTakersUnavailable);
            }
        }

        if (left.Result.Value is { } leftTakers && right.Result.Value is { } rightTakers)
        {
            var takers = new SetPieceTakers
            {
                Corners = Sides(leftTakers, rightTakers, CornersType, Resolve),
                FreeKickDirect = Sides(leftTakers, rightTakers, FreeKickDirectType, Resolve),
                FreeKickWide = Sides(leftTakers, rightTakers, FreeKickWideType, Resolve),
                FreeKickLong = Sides(leftTakers, rightTakers, FreeKickLongType, Resolve),
                ThrowIns = Sides(leftTakers, rightTakers, ThrowInsType, Resolve)
            };

            foreach (var (kind, sides) in new[]
                     {
                         ("corners", takers.Corners), ("freeKickDirect", takers.FreeKickDirect), ("freeKickWide", takers.FreeKickWide),
                         ("freeKickLong", takers.FreeKickLong), ("throwIns", takers.ThrowIns)
                     })
            {
                if (sides is null && !(takers.Corners is null && takers.FreeKickDirect is null && takers.FreeKickWide is null
                                       && takers.FreeKickLong is null && takers.ThrowIns is null))
                {
                    warnings.Add($"{kind} takers unavailable: the game sent no list for them on both sides.");
                }
            }

            if (new[] { takers.Corners, takers.FreeKickDirect, takers.FreeKickWide, takers.FreeKickLong, takers.ThrowIns }.All(sides => sides is null))
            {
                warnings.Add(TakersUnavailable);
            }
            else
            {
                setPieces.Takers = takers;
            }
        }

        if (unnamed.Count > 0)
        {
            warnings.Add($"{unnamed.Count} person(s) named by the game couldn't be matched to a first-team player or the manager " +
                         $"(youth, reserves or someone else at the club): listed with their gameIndex only ({string.Join(", ", unnamed.Order())}).");
        }

        setPieces.Warnings = warnings;
        return setPieces;
    }

    public async Task<List<SetPieceRoutines>> GetSetPieceRoutinesAsync(
        IReadOnlyCollection<string> kinds, CancellationToken cancellationToken = default)
    {
        var people = await ReadPeopleAsync(cancellationToken);
        var reads = await Task.WhenAll(kinds.Select(kind => ReadRoutinesOfKindAsync(kind, people, cancellationToken)));
        return reads.OfType<SetPieceRoutines>().ToList();
    }

    // The first routine says how many there are; the others are read after it, a few at a time.
    private async Task<SetPieceRoutines?> ReadRoutinesOfKindAsync(
        string kind, Dictionary<int, SetPiecePerson> people, CancellationToken cancellationToken)
    {
        var type = SetPieceKinds.TypeOf(kind) ?? throw new GameRejectedException($"'{kind}' isn't a kind of set piece with routines.");
        var first = await ReadRoutineAsync(type, 0, cancellationToken);

        if (first is null)
        {
            return null;
        }

        var count = Math.Clamp(first.Count ?? 1, 1, TacticConstants.SetPieceMaxRoutineReads);
        var rest = await Task.WhenAll(Enumerable.Range(1, count - 1).Select(index => ReadRoutineAsync(type, index, cancellationToken)));
        var routines = new SetPieceRoutines { Kind = kind, Count = count, Max = first.Max };

        foreach (var (routine, index) in new[] { first }.Concat(rest).Select((routine, index) => (routine, index)))
        {
            if (routine is not null)
            {
                routines.Routines.Add(RoutineOf(routine, index, people));
            }
        }

        return routines;
    }

    private async Task<BridgeSetPieceRoutineDto?> ReadRoutineAsync(int type, int index, CancellationToken cancellationToken)
    {
        var record = await bridge.GetRecordAsync<BridgeSetPieceRoutineDto>(
            OnSetPieces()
                .Context(TacticConstants.SetPieceType, (long)type)
                .Context(TacticConstants.SetPieceSide, 0L)
                .Context(TacticConstants.SetPieceScenario, TacticConstants.SetPieceScenarioDefault)
                .Context(TacticConstants.SetPieceRoutineIndex, (long)index)
                .Props([
                    TacticConstants.SetPieceRoutine + ".SetPieceRoutineName", TacticConstants.SetPieceRoutine + ".SetPieceRoutineEffectiveness",
                    TacticConstants.SetPieceRoutine + ".SetPieceRoutineCount", TacticConstants.SetPieceRoutine + ".SetPieceMaxRoutines",
                    TacticConstants.SetPieceRoutine + ".SetPieceTaker", TacticConstants.SetPieceRoutine + ".InTheBoxList",
                    TacticConstants.SetPieceRoutine + ".OutTheBoxList"
                ]),
            cancellationToken);

        return record.Values.InTheBox is null && record.Values.OutOfTheBox is null ? null : record.Values;
    }

    private static SetPieceRoutine RoutineOf(BridgeSetPieceRoutineDto dto, int index, Dictionary<int, SetPiecePerson> people)
    {
        SetPiecePerson? Person(BridgeReferenceDto? reference)
        {
            return reference?.Index is { } gameIndex ? people.GetValueOrDefault(gameIndex) ?? new SetPiecePerson(gameIndex) : null;
        }

        IEnumerable<RoutineCategory> Categories(List<BridgeRoutineCategoryDto>? categories, string zone)
        {
            return (categories ?? []).Select(category => new RoutineCategory
            {
                Type = category.SetPieceCategoryType,
                Zone = zone,
                Spots = (category.SetPieceCategoryInstructionList ?? []).Select(spot => new RoutineSpot
                {
                    Slot = spot.Index,
                    Name = spot.Name,
                    Player = Person(spot.Player),
                    Instruction = string.IsNullOrEmpty(spot.SetPieceInstruction?.DisplayValue) ? null : spot.SetPieceInstruction.DisplayValue,
                    InstructionId = spot.SetPieceInstruction?.PropertyValue?.SetPieceInstruction,
                    Options = (spot.SetPieceInstructionOptionsList ?? [])
                        .Where(option => option.RowData?.DisplayValue is not null)
                        .Select(option => new RoutineOption(option.RowData!.DisplayValue!, option.Disabled != true))
                        .ToList()
                }).ToList()
            });
        }

        return new SetPieceRoutine
        {
            Index = index,
            Name = dto.Name,
            Effectiveness = dto.Effectiveness,
            Taker = Person(dto.Taker),
            Categories = [.. Categories(dto.InTheBox, "inTheBox"), .. Categories(dto.OutOfTheBox, "outOfTheBox")]
        };
    }

    public const string NoLineupSelectedWarning =
        "no lineup selected: the game holds no player for the eleven slots (their names are empty because there is no selection, not because the read failed); pick them with set_tactic lineup.";

    public const string LineupPlayersUnavailable =
        "lineup players unavailable: the game didn't answer the eleven slots' players (the lineup may exist but could not be read); try again.";

    public const string NotInSquadNote = "not in the first-team squad: the game holds a player here that the first-team squad read doesn't list (a youth player, say), so his name and id are unknown.";

    public const string EmptyBenchWarning =
        "the bench is empty: no substitutes are selected (set_tactic bench takes up to the bench's places).";

    public const string CaptainsUnavailable = "captain or vice-captain unavailable: the game didn't send them (the team may have none).";
    public const string ResponsibilityUnavailable = "responsibility unavailable: the game didn't send it.";
    public const string TakersUnavailable = "takers unavailable: the game sent no list for either side of the pitch.";
    public const string PenaltyTakersUnavailable = "penalty takers unavailable: the game didn't send them.";

    // The game's set-piece types. Its three throw-in types (2, 5 and 6) answer with the same list; type 2 is read for it.
    private const int CornersType = 0;
    private const int FreeKickDirectType = 1;
    private const int ThrowInsType = 2;
    private const int FreeKickWideType = 3;
    private const int FreeKickLongType = 4;

    private async Task<(SetPiecePlayer? Captain, SetPiecePlayer? ViceCaptain)> ReadCaptainsAsync(CancellationToken cancellationToken)
    {
        var captains = await bridge.GetRecordAsync<BridgeCaptainsDto>(
            BridgeQuery.FromHuman()
                .Base(TacticConstants.TeamPath)
                .WithHumanAndTeam()
                .Props([TacticConstants.CaptainName, TacticConstants.CaptainId, TacticConstants.ViceCaptainName, TacticConstants.ViceCaptainId]),
            cancellationToken);

        var team = captains.Values;
        return (Player(team.CaptainId, team.CaptainName), Player(team.ViceCaptainId, team.ViceCaptainName));
    }

    private static BridgeQuery OnSetPieces()
    {
        return BridgeQuery.FromHuman()
            .Base(TacticConstants.SetPieceBase)
            .Context(TacticConstants.TacticFlag, true)
            .WithHumanAndTeam();
    }

    private async Task<BridgeSetPieceAdminDto> ReadSetPieceAdminAsync(CancellationToken cancellationToken)
    {
        var record = await bridge.GetRecordAsync<BridgeSetPieceAdminDto>(
            OnSetPieces().Props([TacticConstants.SetPieceResponsibility, TacticConstants.SetPiecePenaltyTakers]), cancellationToken);

        return record.Values;
    }

    // One answer per kind of set piece (types 0 to 4), keyed by the type the item was read with.
    private async Task<Dictionary<int, List<BridgeSetPieceTakerDto>>> ReadTakersAsync(int side, CancellationToken cancellationToken)
    {
        var list = await bridge.GetListAsync<BridgeSetPieceTakersDto>(
            OnSetPieces()
                .Context(TacticConstants.SetPieceSide, side)
                .Context(TacticConstants.SetPieceScenario, TacticConstants.SetPieceScenarioDefault)
                .Each(TacticConstants.SetPieceType, 0, TacticConstants.SetPieceLastType)
                .Props([TacticConstants.SetPieceTakerList]),
            cancellationToken,
            gapsExpected: true);

        var takers = new Dictionary<int, List<BridgeSetPieceTakerDto>>();

        foreach (var item in list.Items)
        {
            if (item.Context is { } context && context.TryGetValue(TacticConstants.SetPieceType, out var type)
                && type.ValueKind == System.Text.Json.JsonValueKind.Number && type.TryGetInt32(out var kind) && item.Values.Takers is { } listed)
            {
                takers[kind] = listed;
            }
        }

        return takers;
    }

    // The squad's players and the user's manager by the game's database index, which is what a person reference carries.
    private async Task<Dictionary<int, SetPiecePerson>> ReadPeopleAsync(CancellationToken cancellationToken)
    {
        var squad = bridge.GetSquadAsync<BridgePersonNameDto>([GameConstants.Name, GameConstants.UniqueId], cancellationToken);
        var manager = bridge.GetRecordAsync<BridgePersonNameDto>(
            BridgeQuery.FromHuman().Props([GameConstants.Name, GameConstants.UniqueId]), cancellationToken);

        await Task.WhenAll(squad, manager);

        var people = new Dictionary<int, SetPiecePerson>();

        foreach (var (reference, person) in (await squad).Items.Select(item => (item.Source, item.Values))
                     .Append(((await manager).Source, (await manager).Values)))
        {
            if (reference?.Index is { } index && person.Name is not null)
            {
                people[index] = new SetPiecePerson(index, person.UniqueId, person.Name);
            }
        }

        return people;
    }

    private static SetPieceResponsible? Responsible(bool? managerControls, BridgeReferenceDto? person, Func<BridgeReferenceDto?, SetPiecePerson?> resolve)
    {
        return managerControls is null && person is null
            ? null
            : new SetPieceResponsible { ManagerControls = managerControls, Person = resolve(person) };
    }

    private static List<SetPiecePerson> Ordered(IEnumerable<BridgeSetPieceTakerDto> takers, Func<BridgeReferenceDto?, SetPiecePerson?> resolve)
    {
        return takers.OrderBy(taker => taker.Index).Select(taker => resolve(taker.Player)).OfType<SetPiecePerson>().ToList();
    }

    private static SetPieceTakerSides? Sides(
        Dictionary<int, List<BridgeSetPieceTakerDto>> left, Dictionary<int, List<BridgeSetPieceTakerDto>> right, int type,
        Func<BridgeReferenceDto?, SetPiecePerson?> resolve)
    {
        return left.TryGetValue(type, out var onLeft) && right.TryGetValue(type, out var onRight)
            ? new SetPieceTakerSides { LeftFoot = Ordered(onLeft, resolve), RightFoot = Ordered(onRight, resolve) }
            : null;
    }

    private readonly record struct Outcome<T>(T? Value, string? Failure);

    private static async Task<Outcome<T>> Attempt<T>(string what, Func<Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            return new Outcome<T>(await read(), null);
        }
        catch (GameUnavailableException exception) when (!cancellationToken.IsCancellationRequested)
        {
            return new Outcome<T>(default, $"{what} unavailable: {exception.Message}");
        }
    }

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

    private async Task<(List<LineupPosition> Positions, bool PlayerUnanswered)> LineupAsync(CancellationToken cancellationToken)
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

        // A player the game left pending or rejected is unread, not absent.
        var unanswered = withBall.Concat(withoutBall).Any(item =>
            item.Pending?.Contains(TacticConstants.LineupPlayerId) == true || item.Errors?.ContainsKey(TacticConstants.LineupPlayerId) == true);

        return ((await Task.WhenAll(positions)).ToList(), unanswered);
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
