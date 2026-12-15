using FluentResults;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Application.Text;
using FootballManager.Domain.Players;
using FootballManager.Domain.Tactics;

namespace FootballManager.Application.Services;

public interface ISquadService
{
    Task<Result<Squad>> GetSquadAsync(
        bool includeAttributes = false,
        bool includeHidden = false,
        bool includeStats = false,
        IReadOnlyCollection<string>? statGroups = null,
        IReadOnlyCollection<int>? playerIds = null,
        IReadOnlyCollection<string>? positions = null,
        bool includeContracts = false,
        bool includeLoanedOut = false,
        bool includeRegistration = false,
        bool includeDiscipline = false,
        string? squad = null,
        CancellationToken cancellationToken = default);

    /// <summary>The squads of the user's club (first team, reserves, youth teams), read only.</summary>
    Task<Result<ClubTeams>> GetClubTeamsAsync(CancellationToken cancellationToken = default);
}

public class SquadService(ISquadGameClient gameClient) : ISquadService
{
    public async Task<Result<Squad>> GetSquadAsync(
        bool includeAttributes = false,
        bool includeHidden = false,
        bool includeStats = false,
        IReadOnlyCollection<string>? statGroups = null,
        IReadOnlyCollection<int>? playerIds = null,
        IReadOnlyCollection<string>? positions = null,
        bool includeContracts = false,
        bool includeLoanedOut = false,
        bool includeRegistration = false,
        bool includeDiscipline = false,
        string? squad = null,
        CancellationToken cancellationToken = default)
    {
        // Hidden values are never fetched unless asked for, so they can't leak into an answer by accident.
        var attributes = new List<AttributeDefinition>();

        if (includeAttributes)
        {
            attributes.AddRange(PlayerAttributes.Visible);
        }

        if (includeHidden)
        {
            attributes.AddRange(PlayerAttributes.Hidden);
        }

        var groups = StatGroupNames.Parse(statGroups);

        if (groups.IsFailed)
        {
            return groups.ToResult<Squad>();
        }

        var wanted = ParsePositions(positions);

        if (wanted.IsFailed)
        {
            return wanted.ToResult<Squad>();
        }

        Squad result;

        try
        {
            ClubTeam? chosen = null;
            IReadOnlyList<ClubTeam> clubTeams = [];
            var unreadSquads = 0;

            if (!string.IsNullOrWhiteSpace(squad))
            {
                var teams = await gameClient.GetClubTeamsAsync(cancellationToken);
                clubTeams = teams.Teams;
                unreadSquads = teams.Unread;
                var (found, candidates) = Choose(teams.Teams, squad.Trim());
                chosen = found;

                // With squads the game left unread the list isn't the whole club: a squad not found may be one of them, and a part
                // of a name may also fit one of them. Only a key, an id or a whole name still picks a squad for sure.
                if (teams.Unread > 0 && (chosen is null ? candidates.Count <= 1 : !IsExact(chosen, squad.Trim())))
                {
                    return Result.Fail<Squad>(new GameUnavailableError(
                        $"The game left {teams.Unread} of the club's squads unread, so '{squad.Trim()}' can't be matched for sure. Ask again in a moment, or pass a squad's key, id or whole name."));
                }

                // A key whose team couldn't be looked up isn't known to be missing: the squad may be listed under team<id>.
                if (chosen is null && teams.UnresolvedKeys.Any(key => key.Equals(squad.Trim(), StringComparison.OrdinalIgnoreCase)))
                {
                    return Result.Fail<Squad>(new GameUnavailableError(
                        $"The game didn't answer which squad is '{squad.Trim()}'. Ask again in a moment, or pass the squad's id or name (get_club_teams lists them)."));
                }

                if (chosen is null)
                {
                    return Result.Fail<Squad>(new ValidationError("squad", [candidates.Count > 1
                        ? $"'{squad.Trim()}' matches more than one squad: {Describe(candidates)}. Pass one's key, id or a longer part of its name as squad."
                        : $"The club has no squad '{squad.Trim()}'. Its squads: {Describe(teams.Teams)}. Pass one's key, id or name (or a part of it) as squad (get_club_teams lists them)."
                    ]));
                }

                // Registration, discipline and the loan list read the user's own squad; they have no meaning for another one.
                if (!chosen.IsFirstTeam && (includeRegistration || includeDiscipline || includeLoanedOut))
                {
                    return Result.Fail<Squad>(new ValidationError("squad", [
                        "includeRegistration, includeDiscipline and includeLoanedOut only exist for the first team: leave them off to read another squad."
                    ]));
                }
            }

            result = chosen is { IsFirstTeam: false }
                ? await gameClient.GetClubSquadAsync(chosen, clubTeams, attributes, includeHidden, includeStats, groups.Value, includeContracts, cancellationToken)
                : await gameClient.GetSquadAsync(attributes, includeHidden, includeStats, groups.Value, includeContracts, cancellationToken);

            if (chosen is { IsFirstTeam: false })
            {
                result.TeamId = chosen.Id;
                result.SquadKey = chosen.Key;
                result.Warnings =
                [
                    .. result.Warnings ?? [],
                    "The season numbers (includeStats, statGroups) are what the game gives for each player, read with this team as the context: they may count the player's matches for the whole club, not only this squad's, and a loaned-in player's may also include matches for other clubs. Compare them with care. Statuses and nextMatch are read with this team as the context too: which next match nextMatch refers to (this squad's or the first team's) is not verified live.",
                    .. unreadSquads > 0
                        ? [$"The game left {unreadSquads} of the club's squads unread: alsoInSquads can't name them, so a missing entry there is unknown, not 'only in this squad'. Ask again in a moment."]
                        : Array.Empty<string>()
                ];
            }

            await gameClient.AddExtrasAsync(result, new SquadExtras(includeRegistration, includeDiscipline), cancellationToken);

            if (includeLoanedOut)
            {
                var loaned = await gameClient.GetLoanedOutAsync(attributes, includeHidden, includeStats, groups.Value, includeContracts, cancellationToken);
                result.LoanedOut = loaned.Players;

                if (loaned.Warnings.Count > 0)
                {
                    result.Warnings = [.. result.Warnings ?? [], .. loaned.Warnings];
                }
            }
        }
        catch (GameUnavailableException exception)
        {
            return Result.Fail<Squad>(new GameUnavailableError(exception.Message));
        }

        // Hidden values are judged on the whole squad: a few players picked out must not look like a masked game.
        result.HiddenDataMasked = includeHidden && !result.HiddenUnread && !result.Players.Concat(result.LoanedOut ?? []).Any(p => p.HasHiddenValues);

        // The game's squad list has no filter of its own, so these narrow what is returned, not what is read.
        if (playerIds is { Count: > 0 })
        {
            var known = result.Players.Concat(result.LoanedOut ?? []).Select(p => p.Id).ToHashSet();
            var unknown = playerIds.Distinct().Where(id => !known.Contains(id)).ToList();

            result.Players = result.Players.Where(p => playerIds.Contains(p.Id)).ToList();
            result.LoanedOut = result.LoanedOut?.Where(p => playerIds.Contains(p.Id)).ToList();

            if (unknown.Count > 0)
            {
                result.Warnings = [.. result.Warnings ?? [], $"No player with id {string.Join(", ", unknown)} is in the squad{(includeLoanedOut ? " or on loan out" : " (loaned-out players need includeLoanedOut)")}, so they're left out. Ids come from get_squad."];
            }
        }

        if (wanted.Value.Count > 0)
        {
            var unread = result.Players.Concat(result.LoanedOut ?? []).Where(p => p.PositionCodes is null).Select(Label).ToList();

            result.Players = result.Players.Where(p => p.PositionCodes?.Intersect(wanted.Value).Any() == true).ToList();
            result.LoanedOut = result.LoanedOut?.Where(p => p.PositionCodes?.Intersect(wanted.Value).Any() == true).ToList();

            if (unread.Count > 0)
            {
                result.Warnings = [.. result.Warnings ?? [], $"Position not read for {string.Join(", ", unread)}, so they're left out of the positions filter."];
            }
        }

        // Said after the filters, so it only names the players in the answer.
        var incomplete = result.Players.Concat(result.LoanedOut ?? []).Where(p => p.ContractIncomplete).Select(Label).ToList();

        if (includeContracts && incomplete.Count > 0)
        {
            result.Warnings = [.. result.Warnings ?? [], $"The game hadn't sent all of the contract for {string.Join(", ", incomplete)}: a missing value there is unknown, not zero. Ask again in a moment."];
        }

        return Result.Ok(result);
    }

    public async Task<Result<ClubTeams>> GetClubTeamsAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return Result.Ok(await gameClient.GetClubTeamsAsync(cancellationToken));
        }
        catch (GameUnavailableException exception)
        {
            return Result.Fail<ClubTeams>(new GameUnavailableError(exception.Message));
        }
    }

    // By the slot's key, the team's id or its name as the game writes it (the user typing what the game shows); "first" is also
    // what a missing selector means. Nothing here decides anything from the game's text: the name is only what the user typed.
    private static bool IsExact(ClubTeam team, string selector) =>
        team.Key.Equals(selector, StringComparison.OrdinalIgnoreCase)
        || team.Id.ToString(System.Globalization.CultureInfo.InvariantCulture) == selector
        || team.Name.Equals(selector, StringComparison.OrdinalIgnoreCase);

    private static (ClubTeam? Team, List<ClubTeam> Candidates) Choose(IReadOnlyList<ClubTeam> teams, string selector)
    {
        var exact = teams.FirstOrDefault(t => t.Key.Equals(selector, StringComparison.OrdinalIgnoreCase))
                    ?? (int.TryParse(selector, out var id) ? teams.FirstOrDefault(t => t.Id == id) : null);

        if (exact is not null)
        {
            return (exact, []);
        }

        // The name as the user types it: the whole name, or a part of it that only one squad has, ignoring case, accents,
        // hyphens and spacing ("sub 20" finds "Ituano Sub-20"). A part several squads share ("Ituano") gives the whole-name match
        // when there is one, else the candidates.
        var wanted = Plain(selector);
        var whole = teams.Where(t => Plain(t.Name) == wanted).ToList();

        if (whole.Count == 1)
        {
            return (whole[0], []);
        }

        var parts = teams.Where(t => Plain(t.Name).Contains(wanted, StringComparison.Ordinal)).ToList();

        return parts.Count == 1 ? (parts[0], []) : (null, parts);
    }

    private static string Plain(string name) =>
        string.Join(' ', GameNames.Normalise(name).Split([' ', '-', '_'], StringSplitOptions.RemoveEmptyEntries));

    private static string Describe(IEnumerable<ClubTeam> teams) =>
        string.Join("; ", teams.Select(t => $"{t.Key} = {t.Name} (id {t.Id})"));

    // A warning never names a player with an empty string ("contract for , :"): without a name, his id says who.
    private static string Label(Player player) => string.IsNullOrWhiteSpace(player.Name) ? $"player {player.Id}" : player.Name;

    private static Result<List<PitchPosition>> ParsePositions(IEnumerable<string>? names)
    {
        var parsed = new List<PitchPosition>();
        var errors = new List<string>();

        foreach (var name in (names ?? []).Select(n => n.Trim()))
        {
            // Matched by name: Enum.TryParse would also take a number ("3") or a list ("DL,DR").
            if (Enum.GetNames<PitchPosition>().FirstOrDefault(n => n.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } known)
            {
                parsed.Add(Enum.Parse<PitchPosition>(known));
            }
            else
            {
                errors.Add($"Unknown position '{name}'. Use any of: {string.Join(", ", Enum.GetNames<PitchPosition>())}.");
            }
        }

        return errors.Count > 0
            ? Result.Fail<List<PitchPosition>>(new ValidationError("positions", errors))
            : Result.Ok(parsed.Distinct().ToList());
    }
}
