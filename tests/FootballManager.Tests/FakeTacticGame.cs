using System.Text.Json;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Domain.Tactics;
using FootballManager.Domain.Tactics.Editing;

namespace FootballManager.Tests;

// A game that behaves like the tactics screen: writes change what it holds, reads hand out copies (as the plugin
// answers anew each time), and a write the game answers differently leaves the answer in its state too.
internal sealed class FakeTacticGame : ITacticEditorGameClient
{
    private static readonly string[] Shapes = ["4-4-2", "3-4-3", "5-3-2"];
    private int _writesDone;

    public List<string> Writes { get; } = [];
    public Dictionary<string, string> Overrides { get; } = [];
    public Dictionary<string, Exception> Throws { get; } = [];
    public Dictionary<string, List<string>> RolesAt { get; } = [];
    public Dictionary<(int, bool), Dictionary<string, PlayerInstructionSetting>> Instructions { get; } = [];
    public bool FailReads { get; set; }
    public int? ReadsFailAfterWrites { get; set; }
    public bool IgnorePicks { get; set; }
    public int RoleCalls { get; private set; }

    public TacticOptions Options { get; } = new()
    {
        ActiveSlot = 1,
        Styles = [new("Balanced", null), new("Gegenpress", null)],
        Mentalities = [new("Balanced", null), new("Positive", null), new("Cautious", null)],
        Formations = new ByPhase<List<TacticOption>>
        {
            InPossession = [.. Shapes.Select(s => new TacticOption(s, null))],
            OutOfPossession = [.. Shapes.Select(s => new TacticOption(s, null))]
        },
        TeamInstructions = [new TeamInstructionOptions { Key = "Tempo", Options = [new("Slow", null), new("Fast", null)] }],
        PlayerInstructions =
        [
            new PlayerInstructionGroup { Key = "Dribble", InPossession = true, Options = [new("More", null), new("Less", null), new("None", null)] },
            new PlayerInstructionGroup { Key = "Passing", InPossession = true, Options = [new("Direct", null), new("Short", null)] }
        ],
        Roles = new ByPhase<List<string>>
        {
            InPossession = ["Keeper", "SweeperKeeper", "Stopper", "Fullback", "Playmaker", "Poacher"],
            OutOfPossession = ["Keeper", "Stopper", "Fullback", "Playmaker", "Poacher"]
        }
    };

    // Players 1-11 start (slot index = id - 1), 12-20 don't; the bench's places are 11 to 17, all empty.
    public EditableTactic Tactic { get; } = Build();

    private static EditableTactic Build()
    {
        string[] positions = ["GK", "DR", "DCL", "DCR", "DL", "DML", "DMR", "MR", "ML", "STL", "STR"];

        return new EditableTactic
        {
            ActiveSlot = 1,
            Slots = [1, 2, 3],
            Style = "Balanced",
            Mentality = "Balanced",
            Formation = new ByPhase<string> { InPossession = "4-4-2", OutOfPossession = "4-4-2" },
            TeamInstructions = new Dictionary<string, string?> { ["Tempo"] = "Slow" },
            Lineup = [.. positions.Select((code, index) =>
            {
                TacticalPosition.TryParse(code, out var position);
                return new EditableSlot
                {
                    Index = index,
                    PlayerId = index + 1,
                    PlayerName = $"Player {index + 1}",
                    Position = new ByPhase<TacticalPosition> { InPossession = position, OutOfPossession = position },
                    Role = new ByPhase<string> { InPossession = "Stopper", OutOfPossession = "Stopper" }
                };
            })],
            Bench = [.. Enumerable.Range(11, 7).Select(index => new BenchPlace { Index = index })],
            Squad = Enumerable.Range(1, 20).ToDictionary(id => id, id => $"Player {id}")
        };
    }

    public Task<TacticOptions> GetOptionsAsync(CancellationToken cancellationToken = default) => Read(() => Clone(Options));

    public Task<EditableTactic> GetTacticAsync(CancellationToken cancellationToken = default) => Read(() => Clone(Tactic));

    public Task<List<RoleRating>> GetRolesAsync(int playerId, PitchPosition position, bool inPossession, CancellationToken cancellationToken = default)
    {
        RoleCalls++;
        var keys = RolesAt.GetValueOrDefault(position.ToString()) ?? ["Keeper", "Stopper", "Fullback", "Playmaker", "Poacher"];
        return Task.FromResult(keys.Select(key => new RoleRating { Key = key, Role = key, Rating = new Rating(15, 15) }).ToList());
    }

    public Task<Dictionary<string, PlayerInstructionSetting>> GetPlayerInstructionsAsync(int index, bool inPossession, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(Instructions.GetValueOrDefault((index, inPossession)) ?? []);
    }

    public Task<List<PlayerInstructionGroup>> GetPlayerInstructionGroupsAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(new List<PlayerInstructionGroup>());
    }

    public Task SwitchSlotAsync(int slot, CancellationToken cancellationToken = default)
    {
        Record("slot", $"{slot}", "slot");
        Tactic.ActiveSlot = slot;
        return Task.CompletedTask;
    }

    public Task<WriteOutcome> SetStyleAsync(string style, CancellationToken cancellationToken = default)
    {
        var before = Tactic.Style;
        Record("style", style, "style");
        Tactic.Style = Held("style", style);
        return Outcome(before, Tactic.Style);
    }

    public Task<WriteOutcome> SetMentalityAsync(string mentality, CancellationToken cancellationToken = default)
    {
        var before = Tactic.Mentality;
        Record("mentality", mentality, "mentality");
        Tactic.Mentality = Held("mentality", mentality);
        return Outcome(before, Tactic.Mentality);
    }

    public Task<WriteOutcome> SetTeamInstructionAsync(string instruction, string option, CancellationToken cancellationToken = default)
    {
        var before = Tactic.TeamInstructions.GetValueOrDefault(instruction);
        Record("teamInstruction", $"{instruction}={option}", "teamInstruction");
        Tactic.TeamInstructions[instruction] = Held("teamInstruction", option);
        return Outcome(before, Tactic.TeamInstructions[instruction]!);
    }

    public Task<WriteOutcome> SetFormationAsync(bool inPossession, string formation, CancellationToken cancellationToken = default)
    {
        var before = Tactic.Formation.For(inPossession);
        Record("formation", $"{inPossession}={formation}", "formation");

        var held = Held("formation", formation);

        if (inPossession)
        {
            Tactic.Formation.InPossession = held;
        }
        else
        {
            Tactic.Formation.OutOfPossession = held;
        }

        return Outcome(before, held);
    }

    public Task MoveAsync(int index, bool inPossession, TacticalPosition position, CancellationToken cancellationToken = default)
    {
        Record("move", $"{index}:{inPossession}={position.Code}", "move");

        if (inPossession)
        {
            Tactic.Lineup[index].Position.InPossession = position;
        }
        else
        {
            Tactic.Lineup[index].Position.OutOfPossession = position;
        }

        return Task.CompletedTask;
    }

    public Task PickAsync(int index, int playerId, CancellationToken cancellationToken = default)
    {
        Record("pick", $"{index}={playerId}", "pick");

        if (IgnorePicks)
        {
            return Task.CompletedTask;
        }

        var name = Tactic.Squad[playerId];

        if (index < Tactic.Lineup.Count)
        {
            Tactic.Lineup[index].PlayerId = playerId;
            Tactic.Lineup[index].PlayerName = name;
        }
        else
        {
            var place = Tactic.Bench.Single(p => p.Index == index);
            place.PlayerId = playerId;
            place.PlayerName = name;
        }

        return Task.CompletedTask;
    }

    public Task<WriteOutcome> SetRoleAsync(int index, bool inPossession, string role, CancellationToken cancellationToken = default)
    {
        var before = Tactic.Lineup[index].Role.For(inPossession);
        Record("role", $"{index}:{inPossession}={role}", "role");

        var held = Held("role", role);

        if (inPossession)
        {
            Tactic.Lineup[index].Role.InPossession = held;
        }
        else
        {
            Tactic.Lineup[index].Role.OutOfPossession = held;
        }

        return Outcome(before, held);
    }

    public Task<WriteOutcome> SetPlayerInstructionAsync(
        int index, bool inPossession, string group, string option, CancellationToken cancellationToken = default)
    {
        Record("instruction", $"{index}:{inPossession}:{group}={option}", "instruction");
        return Task.FromResult(new WriteOutcome(null, option));
    }

    private static T Clone<T>(T value)
    {
        return JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value))!;
    }

    private void Record(string kind, string text, string throwKey)
    {
        if (Throws.TryGetValue(throwKey, out var exception))
        {
            throw exception;
        }

        Writes.Add($"{kind}:{text}");
        _writesDone++;
    }

    private string Held(string kind, string asked)
    {
        return Overrides.GetValueOrDefault(kind, asked);
    }

    private static Task<WriteOutcome> Outcome(string? before, string after)
    {
        return Task.FromResult(new WriteOutcome(before, after));
    }

    private Task<T> Read<T>(Func<T> read)
    {
        if (FailReads || (ReadsFailAfterWrites is { } limit && _writesDone >= limit && _writesDone > 0))
        {
            throw new GameUnavailableException("down");
        }

        return Task.FromResult(read());
    }
}
