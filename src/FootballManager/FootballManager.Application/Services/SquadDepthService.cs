using FluentResults;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Domain.Players;
using FootballManager.Domain.Tactics;

namespace FootballManager.Application.Services;

public interface ISquadDepthService
{
    /// <summary>
    /// For one tactic slot, every lineup position and role with its best-rated squad candidates and their availability.
    /// The active slot when <paramref name="slot"/> is null.
    /// </summary>
    Task<Result<SquadDepth>> GetSquadDepthAsync(int? slot = null, int top = SquadDepthService.DefaultDepthPlayers, CancellationToken cancellationToken = default);
}

// The depth chart of a tactic: the role tables get_role_fit reads, cut to the positions and roles of the slot's lineup.
// The active slot knows each position and role by key, in both phases. An inactive slot only shows the game's label for each
// position ("MDCD (MAA)", in its display language): the position is the decoder's (see SlotPosition) and the role is the
// abbreviation in brackets, matched to a role of that position only when exactly one has it; otherwise it has no role, and so no
// candidates, rather than a guessed one. Its out-of-possession phase can't be read without switching tactics.
public class SquadDepthService(ITacticsGameClient gameClient, ISquadGameClient squadClient) : ISquadDepthService
{
    public const int DefaultDepthPlayers = 3;
    public const int MaxPlayersPerRole = TacticsService.MaxPlayersPerRole;
    public const int MinSlot = 1;
    public const int MaxSlot = 3;

    private const string InactiveOutOfPossessionNote =
        "Out-of-possession positions and roles are only readable for the active tactic slot without switching tactics in the game.";

    public async Task<Result<SquadDepth>> GetSquadDepthAsync(
        int? slot = null, int top = DefaultDepthPlayers, CancellationToken cancellationToken = default)
    {
        if (slot is < MinSlot or > MaxSlot)
        {
            return Result.Fail<SquadDepth>(new ValidationError(nameof(slot), [$"Slot must be between {MinSlot} and {MaxSlot}."]));
        }

        if (top is < 1 or > MaxPlayersPerRole)
        {
            return Result.Fail<SquadDepth>(new ValidationError(nameof(top), [$"Must be between 1 and {MaxPlayersPerRole}."]));
        }

        try
        {
            var tactics = await gameClient.GetTacticsAsync(null, cancellationToken);

            var selected = slot is { } number
                ? tactics.Slots.FirstOrDefault(s => s.Slot == number)
                : tactics.Slots.FirstOrDefault(s => s.IsActive) ?? tactics.Slots.FirstOrDefault();

            if (selected is null)
            {
                return slot is { } missing
                    ? Result.Fail<SquadDepth>(new ValidationError(nameof(slot), [$"Tactic slot {missing} holds no tactic."]))
                    : Result.Fail<SquadDepth>(new GameUnavailableError("No tactic slot is available in the game."));
            }

            var squad = await squadClient.GetSquadAsync([], false, false, [], false, cancellationToken);
            var players = squad.Players.GroupBy(player => player.Id).ToDictionary(group => group.Key, group => group.First());
            var starters = (tactics.Active?.Lineup ?? [])
                .Where(position => position.PlayerId is not null)
                .GroupBy(position => position.PlayerId!.Value)
                .ToDictionary(group => group.Key, group => group.First().Index);

            var active = selected.IsActive && tactics.Active is { Lineup.Count: > 0 };
            var specs = active
                ? tactics.Active!.Lineup.Select(position => new SlotSpec(
                    position.Index, position.PlayerId, position.PlayerName, Of(position.InPossession), Of(position.OutOfPossession))).ToList()
                : selected.Lineup.Select(position => new SlotSpec(
                    position.Index, position.PlayerId, position.PlayerName, FromLabel(position), null)).ToList();

            // One role table per position and phase, read once.
            var fits = new Dictionary<(PitchPosition Position, bool InPossession), RoleFit>();

            foreach (var pair in specs
                         .SelectMany(spec => new[] { (spec.InPossession, true), (spec.OutOfPossession, false) })
                         .Where(entry => entry.Item1?.Position is not null)
                         .Select(entry => (entry.Item1!.Position!.Position, entry.Item2))
                         .Distinct())
            {
                fits[pair] = await gameClient.GetRoleFitAsync(pair.Position, pair.Item2, cancellationToken);
            }

            var unread = active ? [] : specs.Where(spec => spec.InPossession?.Position is null).Select(spec => spec.Index).ToList();

            var warnings = new List<string>(squad.Warnings ?? []);
            var unreadStatuses = players.Values.Where(player => player.StatusesUnread).Select(player => player.Name).ToList();

            if (unreadStatuses.Count > 0)
            {
                warnings.Add($"The squad read left the statuses of {unreadStatuses.Count} player(s) unread, so they come without nextMatch: " +
                             "that says nothing about their availability.");
            }

            return Result.Ok(new SquadDepth
            {
                Warnings = warnings,
                Slot = selected.Slot,
                Name = selected.Name,
                IsActive = selected.IsActive,
                InPossessionFormation = active ? tactics.Active!.InPossessionFormation : null,
                OutOfPossessionFormation = active ? tactics.Active!.OutOfPossessionFormation : null,
                OutOfPossessionIncluded = active,
                Note = active
                    ? null
                    : InactiveOutOfPossessionNote + (unread.Count > 0
                        ? $" The position of {unread.Count} slot(s) ({string.Join(", ", unread)}) couldn't be told from the game's labels, " +
                          "so they have no candidates: that says nothing about who can play there."
                        : string.Empty),
                Positions = specs.Select(spec => new LineupDepthSlot
                {
                    Index = spec.Index,
                    StarterId = spec.StarterId,
                    StarterName = spec.StarterName,
                    InPossession = BuildPhase(spec.InPossession, true, top, fits, players, starters),
                    OutOfPossession = BuildPhase(spec.OutOfPossession, false, top, fits, players, starters)
                }).ToList()
            });
        }
        catch (GameUnavailableException exception)
        {
            return Result.Fail<SquadDepth>(new GameUnavailableError(exception.Message));
        }
    }

    private static PhaseDepth? BuildPhase(
        PhaseSpec? spec, bool inPossession, int top, Dictionary<(PitchPosition Position, bool InPossession), RoleFit> fits,
        Dictionary<int, Player> players, Dictionary<int, int> starters)
    {
        if (spec is null)
        {
            return null;
        }

        RoleCandidates? role = null;

        if (spec.Position is { } position && fits.TryGetValue((position.Position, inPossession), out var fit))
        {
            role = MatchRole(fit.Roles, spec);
        }

        return new PhaseDepth
        {
            Position = spec.Position,
            RoleKey = role?.Key ?? spec.RoleKey,
            Role = role?.Role ?? spec.Role,
            RoleShortName = role?.ShortName ?? spec.RoleShortName,
            RoleKnown = role is not null,
            Candidates = role is null
                ? []
                : role.Players
                    .OrderByDescending(player => player.Rating.Max).ThenByDescending(player => player.Rating.Min)
                    .Take(top)
                    .Select(player => new DepthCandidate
                    {
                        PlayerId = player.PlayerId,
                        Name = player.Name,
                        Rating = player.Rating,
                        Player = players.GetValueOrDefault(player.PlayerId),
                        IsStarter = starters.ContainsKey(player.PlayerId),
                        LineupIndex = starters.TryGetValue(player.PlayerId, out var index) ? index : null
                    })
                    .ToList()
        };
    }

    // By key when the slot has one (the active tactic); else by the abbreviation or the name, only when exactly one role has it.
    internal static RoleCandidates? MatchRole(List<RoleCandidates> roles, PhaseSpec spec)
    {
        if (!string.IsNullOrWhiteSpace(spec.RoleKey))
        {
            return roles.FirstOrDefault(role => string.Equals(role.Key, spec.RoleKey, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(spec.RoleShortName))
        {
            var byShortName = roles.Where(role => string.Equals(role.ShortName, spec.RoleShortName, StringComparison.OrdinalIgnoreCase)).ToList();
            return byShortName.Count == 1 ? byShortName[0] : null;
        }

        if (!string.IsNullOrWhiteSpace(spec.Role))
        {
            var byName = roles.Where(role => string.Equals(role.Role, spec.Role, StringComparison.OrdinalIgnoreCase)).ToList();
            return byName.Count == 1 ? byName[0] : null;
        }

        return null;
    }

    private static PhaseSpec Of(PositionAssignment assignment)
    {
        return new PhaseSpec(assignment.Position, assignment.RoleKey, assignment.Role, assignment.RoleShortName);
    }

    // The abbreviation in brackets after the position: "MDCD (MAA)" is MAA. The text is only matched against the game's own
    // abbreviations in its role tables, never interpreted.
    private static PhaseSpec FromLabel(SlotPosition position)
    {
        var label = position.InPossession?.Trim();
        string? shortName = null;

        if (label is not null && label.IndexOf('(') is var open and >= 0 && label.IndexOf(')', open + 1) is var close and > 0)
        {
            shortName = label[(open + 1)..close].Trim();
        }

        return new PhaseSpec(position.Position, null, null, string.IsNullOrEmpty(shortName) ? null : shortName);
    }

    private sealed record SlotSpec(int Index, int? StarterId, string? StarterName, PhaseSpec? InPossession, PhaseSpec? OutOfPossession);

    internal sealed record PhaseSpec(TacticalPosition? Position, string? RoleKey, string? Role, string? RoleShortName);
}
