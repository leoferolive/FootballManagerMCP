using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Domain.Tactics;

namespace FootballManager.Tests;

// A game that behaves like the Set Pieces screen: writes change what it holds, reads hand out what it holds now. Players
// 11-16 are the squad (FM id 2000000000 + n, game index 1000 + n).
internal sealed class FakeSetPieceGame : ITacticsGameClient, ISetPieceEditorGameClient
{
    public const int IdBase = 2000000000;

    public Dictionary<(string Kind, string Foot), List<int>> Takers { get; } = new()
    {
        [(SetPieceKinds.Corners, "left")] = [1011, 1012, 1013],
        [(SetPieceKinds.Corners, "right")] = [1014, 1011],
        [(SetPieceKinds.FreeKickDirect, "left")] = [],
        [(SetPieceKinds.FreeKickDirect, "right")] = [1015],
        [(SetPieceKinds.ThrowIns, "left")] = [1016],
        [(SetPieceKinds.ThrowIns, "right")] = [1016]
    };

    public List<int> Penalties { get; } = [1011, 1012, 1013, 1014];
    public bool TakersDelegated { get; set; }
    public bool TacticDelegated { get; set; }
    public bool PersonnelDelegated { get; set; }

    /// <summary>What the assistant puts in a list he is asked to fill.</summary>
    public List<int> AssistantPicks { get; set; } = [1015, 1016];

    public bool IgnoreWrites { get; set; }
    public bool NoReferenceForAdds { get; set; }
    public bool ResponsibilityUnknown { get; set; }
    public Exception? RejectWith { get; set; }
    public Exception? ReadsFailWith { get; set; }
    public List<string> Writes { get; } = [];

    public List<SetPieceRoutines> Routines { get; } =
    [
        new SetPieceRoutines
        {
            Kind = SetPieceKinds.Corners,
            Count = 1,
            Routines =
            [
                new SetPieceRoutine
                {
                    Index = 0,
                    Name = "Routine 1",
                    Categories =
                    [
                        Category(4, "inTheBox", Spot(0, "a1", 5, "Attack Near Post"), Spot(1, "a2", 6, "Attack Far Post")),
                        Category(7, "inTheBox", Spot(0, "b1", 4, "Go Forward")),
                        Category(5, "outOfTheBox", Spot(0, "d1", 3, "Stay Back"))
                    ]
                }
            ]
        }
    ];

    private static readonly (string Label, bool Enabled)[] Options =
    [
        ("Go Forward", true), ("Attack Near Post", true), ("Attack Far Post", true), ("Stay Back", true), ("Mark Keeper", false)
    ];

    private static RoutineCategory Category(int type, string zone, params RoutineSpot[] spots)
    {
        return new RoutineCategory { Type = type, Zone = zone, Spots = [.. spots] };
    }

    private static RoutineSpot Spot(int slot, string name, int id, string instruction)
    {
        return new RoutineSpot
        {
            Slot = slot,
            Name = name,
            Instruction = instruction,
            InstructionId = id,
            Options = [.. Options.Select(option => new RoutineOption(option.Label, option.Enabled))]
        };
    }

    private static SetPiecePerson Person(int index) => new(index, IdBase + index - 1000, $"Player {index - 1000}");

    private static SetPieceTakerSides Sides(List<int>? left, List<int>? right) => new()
    {
        LeftFoot = [.. (left ?? []).Select(Person)],
        RightFoot = [.. (right ?? []).Select(Person)]
    };

    private List<int>? List(string kind, string foot) => Takers.GetValueOrDefault((kind, foot));

    public Task<SetPieces> GetSetPiecesAsync(CancellationToken cancellationToken = default)
    {
        if (ReadsFailWith is not null)
        {
            throw ReadsFailWith;
        }

        return Task.FromResult(new SetPieces
        {
            Responsibility = new SetPieceResponsibility
            {
                Takers = new SetPieceResponsible { ManagerControls = ResponsibilityUnknown ? null : !TakersDelegated, Person = new SetPiecePerson(2000, null, "Assistant Coach") },
                Tactic = new SetPieceResponsible { ManagerControls = !TacticDelegated, Person = new SetPiecePerson(2000, null, "Assistant Coach") },
                Personnel = new SetPieceResponsible { ManagerControls = !PersonnelDelegated, Person = new SetPiecePerson(2000, null, "Assistant Coach") }
            },
            PenaltyTakers = [.. Penalties.Select(Person)],
            Takers = new SetPieceTakers
            {
                Corners = Sides(List(SetPieceKinds.Corners, "left"), List(SetPieceKinds.Corners, "right")),
                FreeKickDirect = Sides(List(SetPieceKinds.FreeKickDirect, "left"), List(SetPieceKinds.FreeKickDirect, "right")),
                FreeKickWide = null,
                FreeKickLong = Sides(List(SetPieceKinds.FreeKickLong, "left"), List(SetPieceKinds.FreeKickLong, "right")),
                ThrowIns = Sides(List(SetPieceKinds.ThrowIns, "left"), List(SetPieceKinds.ThrowIns, "right"))
            }
        });
    }

    public Task<List<SetPieceRoutines>> GetSetPieceRoutinesAsync(IReadOnlyCollection<string> kinds, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(Routines.Where(routines => kinds.Contains(routines.Kind)).Select(Copy).ToList());
    }

    private static SetPieceRoutines Copy(SetPieceRoutines routines)
    {
        return new SetPieceRoutines
        {
            Kind = routines.Kind,
            Count = routines.Count,
            Routines = [.. routines.Routines.Select(routine => new SetPieceRoutine
            {
                Index = routine.Index,
                Name = routine.Name,
                Categories = [.. routine.Categories.Select(category => new RoutineCategory
                {
                    Type = category.Type,
                    Zone = category.Zone,
                    Spots = [.. category.Spots.Select(spot => new RoutineSpot
                    {
                        Slot = spot.Slot, Name = spot.Name, Instruction = spot.Instruction, InstructionId = spot.InstructionId, Options = spot.Options
                    })]
                })]
            })]
        };
    }

    public Task<Dictionary<int, int>> GetGameIndexesAsync(IReadOnlyCollection<int> playerIds, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(playerIds.Where(id => id is >= IdBase + 11 and <= IdBase + 16).ToDictionary(id => id, id => id - IdBase + 1000));
    }

    private Task Write(string description, Action change)
    {
        Writes.Add(description);

        if (RejectWith is not null)
        {
            throw RejectWith;
        }

        if (!IgnoreWrites)
        {
            change();
        }

        return Task.CompletedTask;
    }

    public Task RemoveTakerAsync(string kind, string foot, int position, CancellationToken cancellationToken = default)
        => Write($"remove {kind} {foot} {position}", () => Takers[(kind, foot)].RemoveAt(position));

    public Task PrepareAddAsync(string kind, string foot, IReadOnlyList<int> gameIndexes, CancellationToken cancellationToken = default)
    {
        return NoReferenceForAdds ? throw new GameRejectedException("The game offers no reference to the person.") : Task.CompletedTask;
    }

    public Task AddTakersAsync(string kind, string foot, IReadOnlyList<int> gameIndexes, CancellationToken cancellationToken = default)
        => Write($"add {kind} {foot} {string.Join(",", gameIndexes)}", () => Takers[(kind, foot)].AddRange(gameIndexes));

    public Task MoveTakerAsync(string kind, string foot, int from, int to, CancellationToken cancellationToken = default)
        => Write($"move {kind} {foot} {from}>{to}", () => Shift(Takers[(kind, foot)], from, to));

    public Task AskAssistantAsync(string kind, string feet, CancellationToken cancellationToken = default)
        => Write($"assistant {kind} {feet}", () =>
        {
            foreach (var foot in feet == "both" ? new[] { "left", "right" } : [feet])
            {
                Takers[(kind, foot)] = [.. AssistantPicks];
            }
        });

    public Task MovePenaltyTakerAsync(int from, int to, CancellationToken cancellationToken = default)
        => Write($"penalty {from}>{to}", () => Shift(Penalties, from, to));

    public Task SetInstructionAsync(string kind, int routine, int category, int slot, string label, CancellationToken cancellationToken = default)
        => Write($"instruction {kind} {routine} {category}/{slot} {label}", () =>
        {
            var spot = Routines.First(routines => routines.Kind == kind).Routines[routine].Categories
                .Where(found => found.Type == category).SelectMany(found => found.Spots).First(found => found.Slot == slot);
            spot.Instruction = label;
        });

    public Task MoveSpotAsync(string kind, int routine, int fromCategory, int fromSlot, int toCategory, int toSlot, CancellationToken cancellationToken = default)
        => Write($"spot {kind} {routine} {fromCategory}/{fromSlot}>{toCategory}/{toSlot}", () =>
        {
            var categories = Routines.First(routines => routines.Kind == kind).Routines[routine].Categories;
            var from = categories.First(found => found.Type == fromCategory);
            var spot = from.Spots.First(found => found.Slot == fromSlot);
            from.Spots.Remove(spot);

            for (var i = 0; i < from.Spots.Count; i++)
            {
                from.Spots[i].Slot = i;
            }

            var to = categories.First(found => found.Type == toCategory);
            spot.Slot = to.Spots.Count;
            to.Spots.Add(spot);
        });

    private static void Shift(List<int> list, int from, int to)
    {
        var item = list[from];
        list.RemoveAt(from);
        list.Insert(to, item);
    }

    public Task<TeamTactics> GetTacticsAsync(int? slot = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<RoleFit> GetRoleFitAsync(PitchPosition position, bool inPossession, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}
