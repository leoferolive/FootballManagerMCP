using System.Globalization;
using FluentResults;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Application.Text;
using FootballManager.Domain.Percentiles;
using FootballManager.Domain.Players;
using FootballManager.Domain.Teams;

namespace FootballManager.Application.Services;

public interface IPercentilesService
{
    /// <summary>Players ranked against the players of their position group in a competition.</summary>
    Task<Result<PercentileReport>> GetPercentilesAsync(PercentilesQuery query, CancellationToken cancellationToken = default);

    /// <summary>
    /// For other services: the same ranking for any number of players, from the one peer pool read (so every player is ranked
    /// against the same peers and the pool's warnings are said once). Not exposed to callers of the tool, which keeps its limit.
    /// </summary>
    Task<Result<PercentileReport>> GetPercentilesForManyAsync(PercentilesQuery query, CancellationToken cancellationToken = default);

    /// <summary>
    /// For other services: every player of one competition's clubs who can play a group (with the minutes), with his value and
    /// percentile in each stat and his contract, from the one peer pool read (kept for the game date). The reference player is
    /// ranked among the same peers (his own numbers when his club isn't in the competition) and kept apart.
    /// </summary>
    Task<Result<PeerMetrics>> GetPeerMetricsAsync(PeerMetricsQuery query, CancellationToken cancellationToken = default);
}

/// <param name="Group">The position group whose players are listed.</param>
/// <param name="Competition">The competition whose clubs are read, as get_team names it; null for the user's league.</param>
/// <param name="MinMinutes">Players need this many season minutes; null for <see cref="PercentilesService.DefaultMinMinutes"/>.</param>
/// <param name="Metrics">Stat keys and composites to read; null for the group's defaults.</param>
/// <param name="Reference">A player to rank among them, read with his season numbers (<see cref="Player.StatGroups"/>); optional.</param>
public sealed record PeerMetricsQuery(
    PositionGroup Group,
    string? Competition = null,
    int? MinMinutes = null,
    IReadOnlyList<string>? Metrics = null,
    Player? Reference = null);

/// <param name="Players">FM ids of the players to rank (1 to <see cref="PercentilesService.MaxPlayers"/>).</param>
/// <param name="Competition">The competition whose clubs are the peers, as get_team names it; null for the user's league.</param>
/// <param name="PositionGroup">The group to rank in; null for the default of the groups each player can play (see PositionGroups.Default).</param>
/// <param name="MinMinutes">Peers (and the player) need this many season minutes; null for <see cref="PercentilesService.DefaultMinMinutes"/>.</param>
/// <param name="Metrics">Stat keys and composites to rank; null for the group's defaults.</param>
/// <param name="Composites">Add the group's composites to the default stats.</param>
/// <param name="Refresh">Read the clubs again even when they were read on this game date.</param>
/// <param name="Squad">
/// Another squad of the user's club (key, id or name, as for get_squad) the players are read from, with their season numbers: they are then
/// ranked against the peers of the user's league (or of <paramref name="Competition"/>), never against their own squad's league.
/// </param>
/// <param name="External">
/// For other services: players already read elsewhere (another squad of the club, with their season numbers) who are ranked against the
/// peers of the one competition read, whatever league they play in. Left out of the league lookups.
/// </param>
public sealed record PercentilesQuery(
    IReadOnlyList<int> Players,
    string? Competition = null,
    string? PositionGroup = null,
    int? MinMinutes = null,
    IReadOnlyList<string>? Metrics = null,
    bool Composites = false,
    bool Refresh = false,
    string? Squad = null,
    IReadOnlyList<Player>? External = null);

// The peers are the players of a competition's clubs: each squad is one read (all stat groups, so any stat can be ranked
// from one pool), the clubs read a few at a time, and each squad is kept for the game date (a club that failed is read
// again by the next request, the others aren't). A player's percentile in a stat is the share of the players of his
// position group (those who can play it, with the minutes) that he beats, ties counting half.
public partial class PercentilesService(ITeamsGameClient gameClient, IPlayerLeagueGameClient leagues, PeerPoolCache cache, ISquadService squads) : IPercentilesService, IPeerPoolReader
{
    public const int MaxPlayers = 10;
    public const int MaxMetrics = 30;
    public const int DefaultMinMinutes = 900;
    public const int MaxMinMinutes = 5000;

    /// <summary>More clubs than any league has; a cup or continental competition's team list can run past it.</summary>
    public const int MaxTeams = 40;

    /// <summary>Under this many values of a stat (the player's own included), a percentile isn't given.</summary>
    public const int MinPeers = 5;

    private const int SmallGroup = 10;
    private const int ReadsAtOnce = 4;

    private static readonly PositionGroup[] Groups = Enum.GetValues<PositionGroup>();

    public async Task<Result<PercentileReport>> GetPercentilesAsync(PercentilesQuery query, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(query.Squad))
        {
            return await RunAsync(query, MaxPlayers, findLeagues: true, cancellationToken);
        }

        // The players of another squad aren't in any league's clubs: they are read from their squad (with the season numbers every
        // stat needs) and ranked against the peers of the user's league, which the report says.
        var checkedQuery = Check(query, MaxPlayers);

        if (checkedQuery.IsFailed)
        {
            return checkedQuery.ToResult<PercentileReport>();
        }

        var squad = await squads.GetSquadAsync(
            includeStats: true, statGroups: Enum.GetNames<PlayerStatGroup>(), includeContracts: true, squad: query.Squad, cancellationToken: cancellationToken);

        if (squad.IsFailed)
        {
            return squad.ToResult<PercentileReport>();
        }

        // The first team is in its league's clubs already: the usual way finds and ranks it.
        if (squad.Value.SquadKey is null)
        {
            return await RunAsync(query, MaxPlayers, findLeagues: true, cancellationToken);
        }

        var wanted = query.Players.ToHashSet();
        var read = squad.Value.Players.Where(p => wanted.Contains(p.Id)).ToList();
        var missing = query.Players.Except(read.Select(p => p.Id)).ToList();

        // A player the squad doesn't have is never looked up in the game's search: he is not ranked, said in a warning.
        Result<PercentileReport> result;

        if (read.Count == 0)
        {
            result = Result.Ok(new PercentileReport { Competition = string.Empty, MinMinutes = checkedQuery.Value.Minutes });
        }
        else
        {
            result = await RunAsync(query with { Players = read.Select(p => p.Id).ToList(), External = read }, MaxPlayers, findLeagues: true, cancellationToken);
        }

        if (result.IsSuccess)
        {
            result.Value.NotFound.AddRange(missing);
            var notes = new List<string>(squad.Value.Warnings ?? []);

            if (missing.Count > 0)
            {
                notes.Add($"No player with id {string.Join(", ", missing)} is in the squad {squad.Value.SquadKey}, so they are not ranked (a player of another squad of the club needs that squad). Ids come from get_squad.");
            }

            result.Value.Warnings.InsertRange(0, notes.Where(n => !result.Value.Warnings.Contains(n)));
        }

        return result;
    }

    public Task<Result<PercentileReport>> GetPercentilesForManyAsync(PercentilesQuery query, CancellationToken cancellationToken = default)
    {
        return RunAsync(query, int.MaxValue, findLeagues: false, cancellationToken);
    }

    private async Task<Result<PercentileReport>> RunAsync(PercentilesQuery query, int maxPlayers, bool findLeagues, CancellationToken cancellationToken)
    {
        var checkedQuery = Check(query, maxPlayers);

        if (checkedQuery.IsFailed)
        {
            return checkedQuery.ToResult<PercentileReport>();
        }

        var (group, minutes, metrics) = checkedQuery.Value;

        try
        {
            var competitions = await gameClient.GetCompetitionTeamsAsync(cancellationToken);
            var competition = Find(query.Competition, competitions);

            if (competition.IsFailed)
            {
                return competition.ToResult<PercentileReport>();
            }

            var date = await gameClient.GetGameDateAsync(cancellationToken);

            if (query.Refresh)
            {
                cache.Clear();
            }

            var own = competition.Value;
            var runs = new List<PoolRun>();
            var warnings = new List<string>();
            var byLeague = findLeagues && string.IsNullOrWhiteSpace(query.Competition);

            if (!byLeague)
            {
                if (TooBig(own) is { } big)
                {
                    return big;
                }

                runs.Add(await ReadPoolAsync(own, date, cancellationToken));
            }
            else
            {
                // The players read from another squad belong to no league's clubs: they aren't looked up (no search in the game) and
                // are ranked against the user's league, read here when no looked-up player brought it.
                var external = query.External?.Select(p => p.Id).ToHashSet() ?? [];
                var lookups = external.Count == 0 ? query : query with { Players = query.Players.Where(id => !external.Contains(id)).ToList() };
                var unanswered = lookups.Players.Count > 0 ? await PoolsByLeagueAsync(lookups, own, date, runs, warnings, cancellationToken) : null;

                // Nothing ranked because the game didn't answer (busy, gone, a league unreadable): that is the error, not a
                // report of players not found.
                if (runs.Count == 0 && (unanswered is not null || warnings.Any(w => w.Contains("Its players are not ranked", StringComparison.Ordinal))))
                {
                    throw Unranked(unanswered, warnings);
                }

                // The user's own league, where the players the game couldn't place are looked for, is too big to read: that is the
                // `competition` to change. Players each left out with a warning of his own are a report of not-found players instead.
                if (runs.Count == 0 && warnings.Any(w => w.Contains("aren't ranked", StringComparison.Ordinal)))
                {
                    return Result.Fail<PercentileReport>(new ValidationError("competition", warnings));
                }

                if (external.Count > 0 && !runs.Any(run => ReferenceEquals(run.Competition, own)))
                {
                    if (TooBig(own) is { } tooBig)
                    {
                        return tooBig;
                    }

                    runs.Add(await ReadPoolAsync(own, date, cancellationToken));
                }
            }

            return Result.Ok(Report(query, runs, warnings, group, minutes, metrics, byLeague, own));
        }
        catch (GameUnavailableException exception)
        {
            return Result.Fail<PercentileReport>(GameUnavailableError.From(exception));
        }
    }

    public async Task<Result<PeerMetrics>> GetPeerMetricsAsync(PeerMetricsQuery query, CancellationToken cancellationToken = default)
    {
        var checkedQuery = Check(new PercentilesQuery([1], query.Competition, query.Group.ToString(), query.MinMinutes, query.Metrics), 1);

        if (checkedQuery.IsFailed)
        {
            return checkedQuery.ToResult<PeerMetrics>();
        }

        var (_, minMinutes, named) = checkedQuery.Value;

        try
        {
            var competition = Find(query.Competition, await gameClient.GetCompetitionTeamsAsync(cancellationToken));

            if (competition.IsFailed)
            {
                return competition.ToResult<PeerMetrics>();
            }

            if (TooBig(competition.Value) is { } big)
            {
                return big.ToResult<PeerMetrics>();
            }

            var date = await gameClient.GetGameDateAsync(cancellationToken);
            var run = await ReadPoolAsync(competition.Value, date, cancellationToken);
            return Result.Ok(PeerMetricsOf(query, run, minMinutes, named));
        }
        catch (GameUnavailableException exception)
        {
            return Result.Fail<PeerMetrics>(GameUnavailableError.From(exception));
        }
    }

    private static PeerMetrics PeerMetricsOf(PeerMetricsQuery query, PoolRun run, int minMinutes, List<MetricSpec>? named)
    {
        var (pool, read) = (run.Pool, run.Read);
        var specs = named ?? PercentileMetrics.DefaultsFor(query.Group).Select(key => PercentileMetrics.Resolve(key)!).ToList();
        var result = new PeerMetrics
        {
            Competition = pool.Competition,
            Date = pool.Date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            Teams = pool.Teams,
            ClubsRead = pool.Teams - read.Failed.Count,
            PlayersRead = pool.Players.Count,
            FromCache = read.Read == 0 && read.Failed.Count == 0,
            MinMinutes = minMinutes,
            PositionGroup = query.Group
        };

        if (read.Failed.Count > 0)
        {
            result.Warnings.Add(
                $"{result.ClubsRead} of {pool.Teams} clubs read; the game didn't answer for {string.Join(", ", read.Failed.Select(f => f.Club))}. " +
                "Their players are not among the candidates: ask again to read them (the others are kept).");
        }

        PeerPlayer? reference = null;

        if (query.Reference is { } own)
        {
            reference = pool.Players.FirstOrDefault(p => p.Id == own.Id)
                        ?? new PeerPlayer(
                            own.Id, own.Name, -1, string.Empty, PositionGroups.Of(own), PositionGroups.Default(own),
                            own.StatGroups?.Usage.Minutes ?? 0, own.StatGroups, own.Age, own.Contract, own.ClubWageUnanswered);
        }

        var peers = pool.Players
            .Where(p => p.Groups.Contains(query.Group) && p.Minutes >= minMinutes && p.Minutes > 0 && p.Id != reference?.Id)
            .ToList();

        // The ranks are among the peers and the reference together, as his own percentiles are among his peers and him.
        var ranked = reference is null ? peers : [.. peers, reference];
        var columns = specs
            .Select(spec => ranked.Select(p => spec.Value(p, pool)).OfType<double>().ToList())
            .ToList();

        for (var i = 0; i < specs.Count; i++)
        {
            result.Metrics.Add(new PeerMetricInfo
            {
                Key = specs[i].Key,
                Group = specs[i].Group,
                LowerIsBetter = specs[i].LowerIsBetter,
                AllEqual = columns[i].Count > 0 && columns[i].All(v => Math.Abs(v - columns[i][0]) <= 1e-9)
            });
        }

        PeerMetricsPlayer Row(PeerPlayer p)
        {
            var row = new PeerMetricsPlayer
            {
                PlayerId = p.Id,
                Name = p.Name,
                Age = p.Age,
                Team = string.IsNullOrEmpty(p.TeamName) ? null : p.TeamName,
                TeamId = p.TeamId,
                Minutes = p.Minutes,
                Detailed = p.Detail?.Usage.Detailed,
                Contract = p.Contract,
                ClubWageUnanswered = p.ClubWageUnanswered
            };

            for (var i = 0; i < specs.Count; i++)
            {
                var value = specs[i].Value(p, pool);
                row.Values.Add(value);
                row.Percentiles.Add(value is { } v && columns[i].Count >= MinPeers
                    ? PercentileMath.Rank(columns[i], v, specs[i].LowerIsBetter)
                    : null);
            }

            var informative = row.Percentiles.Where((x, i) => x is not null && !result.Metrics[i].AllEqual).Select(x => x!.Value).ToList();
            row.PerformanceScore = informative.Count > 0 ? informative.Average() : null;
            return row;
        }

        result.Players = peers.Select(Row).ToList();
        result.Reference = reference is null ? null : Row(reference);

        if (reference is not null && reference.Minutes < minMinutes)
        {
            result.Warnings.Add($"The reference player has {reference.Minutes} minutes this season, under the {minMinutes} asked for: his numbers are rough.");
        }

        return result;
    }

    private sealed record PoolRun(CompetitionTeams Competition, PeerPool Pool, ClubsRead Read);

    private static Result<PercentileReport>? TooBig(CompetitionTeams found)
    {
        return found.Teams.Count > MaxTeams
            ? Result.Fail<PercentileReport>(new ValidationError(
                "competition",
                [$"{found.Name} has {found.Teams.Count} teams, more than the {MaxTeams} that can be read in one request. Ask for a league."]))
            : null;
    }

    private async Task<PoolRun> ReadPoolAsync(CompetitionTeams found, DateOnly? date, CancellationToken cancellationToken)
    {
        var read = await ReadAsync(found.Teams, date, cancellationToken);

        if (read.Players.Count == 0 && read.Failed.Count > 0)
        {
            throw new GameUnavailableException(
                $"None of the {found.Teams.Count} clubs of {found.Name} could be read ({read.Failed[0].Reason}). Try again.");
        }

        return new PoolRun(found, new PeerPool(found.Name, date, found.Teams.Count, read.Players), read);
    }

    /// <summary>Most leagues one call reads (each costs about a league's clubs of reads).</summary>
    public const int MaxLeagues = 3;

    private static bool IsUserLeague(CompetitionTeams league, CompetitionTeams user)
    {
        // The user's league has no id: a division is his when it holds the user's clubs.
        return league.Teams.Any(team => user.Teams.Any(own => own.Id == team.Id))
               || (league.Id is null && GameNames.Normalise(league.Name) == GameNames.Normalise(user.Name));
    }

    private static bool Same(CompetitionTeams a, CompetitionTeams b)
    {
        return ReferenceEquals(a, b)
               || (a.Id is { } id && b.Id is { } other ? id == other : GameNames.Normalise(a.Name) == GameNames.Normalise(b.Name));
    }

    // No competition asked for: each player is ranked against the league of his club (the user's league when it's that one, as
    // before). A league's squads are read as soon as it is found, before the next player is looked for: a player found through
    // the game's search box is reached by his place in its results, which the next search replaces (and can retype the
    // search_database query). A player whose league can't be found goes to the user's league, where he is found or not as ever.
    // A foreign league the game can't answer for is left out with a warning, and its players are not found.
    // Returns why the game may have left everyone unranked: a game that didn't answer, or else a query it refused; null when
    // it answered every read (a missing item is about that player alone).
    private async Task<GameUnavailableException?> PoolsByLeagueAsync(
        PercentilesQuery query, CompetitionTeams user, DateOnly? date, List<PoolRun> runs, List<string> warnings,
        CancellationToken cancellationToken)
    {
        var unplaced = new List<int>();
        var failed = new List<CompetitionTeams>();
        var limited = new List<int>();
        GameUnavailableException? unanswered = null;

        // A game that didn't answer outweighs a query it refused: asking again may help with the first, never with the second.
        void Unanswered(GameUnavailableException exception)
        {
            if (exception is not GameItemNotFoundException
                && (unanswered is null || (unanswered is GameQueryNotUnderstoodException && exception is not GameQueryNotUnderstoodException)))
            {
                unanswered = exception;
            }
        }

        // The user's league when every club of it is kept for the date: his own players are then found with no lookup.
        if (date is { } day && user.Teams.Count <= MaxTeams && user.Teams.All(club => cache.Get(day, club.Id) is not null))
        {
            var kept = await ReadPoolAsync(user, date, cancellationToken);

            if (query.Players.Any(id => kept.Pool.Players.Any(p => p.Id == id)))
            {
                runs.Add(kept);
            }
        }

        foreach (var id in query.Players)
        {
            if (runs.Any(run => run.Pool.Players.Any(p => p.Id == id)))
            {
                continue;
            }

            // Each search types into the game's search box: once the leagues a call reads are all read, no more are looked for.
            if (runs.Count >= MaxLeagues)
            {
                limited.Add(id);
                continue;
            }

            CompetitionTeams? league;

            try
            {
                league = await leagues.GetLeagueOfPlayerAsync(id, cancellationToken);
            }
            catch (Exception exception) when (exception is GameUnavailableException or GameRejectedException or PlayerNotLocatedException)
            {
                // One player the game can't place, or league it can't read, doesn't spoil the others: he is just not found. A game
                // that didn't answer at all (busy, not running), or a query it refused, is told as such if nobody is ranked; a
                // missing item is about this player.
                if (exception is GameUnavailableException unavailable)
                {
                    Unanswered(unavailable);
                }

                warnings.Add($"Player {id} isn't ranked: {exception.Message}");
                continue;
            }

            if (league is null)
            {
                unplaced.Add(id);
                continue;
            }

            var target = IsUserLeague(league, user) ? user : league;
            warnings.AddRange(league.Warnings?.Where(w => !warnings.Contains(w)) ?? []);

            if (runs.Any(run => Same(run.Competition, target)) || failed.Any(f => Same(f, target)))
            {
                // His club's league was read (or couldn't be) already and doesn't list him.
                continue;
            }

            if (target.Teams.Count > MaxTeams)
            {
                warnings.Add($"{target.Name} has {target.Teams.Count} teams, more than the {MaxTeams} that can be read in one request: player {id} isn't ranked.");
                continue;
            }

            if (runs.Count >= MaxLeagues)
            {
                limited.Add(id);
                continue;
            }

            try
            {
                runs.Add(await ReadPoolAsync(target, date, cancellationToken));
            }
            catch (GameUnavailableException exception) when (!ReferenceEquals(target, user))
            {
                failed.Add(target);
                Unanswered(exception);
                warnings.Add($"{exception.Message} Its players are not ranked.");
            }
        }

        if (unplaced.Count > 0 && !runs.Any(run => ReferenceEquals(run.Competition, user)))
        {
            if (user.Teams.Count > MaxTeams)
            {
                warnings.Add($"{user.Name} has {user.Teams.Count} teams, more than the {MaxTeams} that can be read in one request: players {string.Join(", ", unplaced)} aren't ranked.");
            }
            else if (runs.Count >= MaxLeagues)
            {
                limited.AddRange(unplaced);
            }
            else
            {
                runs.Add(await ReadPoolAsync(user, date, cancellationToken));
            }
        }

        if (limited.Count > 0)
        {
            warnings.Add($"Not ranked: league limit. Players {string.Join(", ", limited)} play in more than the {MaxLeagues} leagues one call reads; ask for them separately.");
        }

        return unanswered;
    }

    // Nobody ranked because of the game: a query it refused stays that (a 422 the caller can't fix by asking again), anything
    // else is a game that didn't answer.
    private static GameUnavailableException Unranked(GameUnavailableException? cause, List<string> warnings)
    {
        var message = string.Join(' ', warnings);

        return cause is GameQueryNotUnderstoodException refused
            ? new GameQueryNotUnderstoodException(message, refused.Selector, refused)
            : new GameUnavailableException(message);
    }

    private static Result<(PositionGroup? Group, int Minutes, List<MetricSpec>? Metrics)> Check(PercentilesQuery query, int maxPlayers)
    {
        var errors = new List<ValidationError>();
        PositionGroup? group = null;
        List<MetricSpec>? metrics = null;

        if (query.Players.Count == 0 || query.Players.Count > maxPlayers || query.Players.Any(id => id <= 0) || query.Players.Distinct().Count() != query.Players.Count)
        {
            errors.Add(new ValidationError("players", [maxPlayers == int.MaxValue ? "Give at least 1 and only different FM player ids." : $"Give 1 to {maxPlayers} different FM player ids."]));
        }

        var minutes = query.MinMinutes ?? DefaultMinMinutes;

        if (minutes is < 0 or > MaxMinMinutes)
        {
            errors.Add(new ValidationError("minMinutes", [$"minMinutes runs from 0 to {MaxMinMinutes}."]));
        }

        if (query.PositionGroup is { } text)
        {
            if (Groups.Select(g => (PositionGroup?)g).FirstOrDefault(g => g.ToString()!.Equals(text.Trim(), StringComparison.OrdinalIgnoreCase)) is { } found)
            {
                group = found;
            }
            else
            {
                errors.Add(new ValidationError("positionGroup", [$"'{text}' isn't a position group. Use any of: {string.Join(", ", Groups)}."]));
            }
        }

        if (query.Metrics is { Count: > 0 } keys)
        {
            var unknown = keys.Where(key => PercentileMetrics.Resolve(key) is null).ToList();
            var totals = unknown.Where(PercentileMetrics.IsTotal).ToList();

            if (keys.Count > MaxMetrics)
            {
                errors.Add(new ValidationError("metrics", [$"Ask for at most {MaxMetrics} metrics."]));
            }
            else if (totals.Count > 0)
            {
                errors.Add(new ValidationError(
                    "metrics",
                    [$"{string.Join(", ", totals)}: a season total or a usage number, which grows with the minutes played, so it can't be " +
                     "ranked. Use its per-90 form where there is one (goalMistakesPer90, savesPer90, expectedGoalsPreventedPer90, ...)."]));
            }
            else if (unknown.Count > 0)
            {
                errors.Add(new ValidationError(
                    "metrics",
                    [$"Unknown metric(s): {string.Join(", ", unknown)}. Use a per-group stat key such as 'pressuresCompletedPer90' or " +
                     $"'defending.interceptionsPer90', or a composite: {string.Join(", ", PercentileMetrics.CompositeNames)}."]));
            }
            else
            {
                metrics = keys.Select(key => PercentileMetrics.Resolve(key)!).DistinctBy(m => m.Key).ToList();
            }
        }

        return errors.Count > 0
            ? Result.Fail<(PositionGroup?, int, List<MetricSpec>?)>(errors)
            : Result.Ok((group, minutes, metrics));
    }

    // By name (ignoring case and accents), or by a name that contains the one given; the user's league when none is given.
    internal static Result<CompetitionTeams> Find(string? competition, List<CompetitionTeams> known)
    {
        if (known.Count == 0)
        {
            return Fail("The game lists no teams to rank against.");
        }

        if (string.IsNullOrWhiteSpace(competition))
        {
            return Result.Ok(known[0]);
        }

        var wanted = GameNames.Normalise(competition);
        var matches = known.Where(c => GameNames.Normalise(c.Name) == wanted).ToList();

        if (matches.Count == 0)
        {
            matches = known.Where(c => GameNames.Normalise(c.Name).Contains(wanted)).ToList();
        }

        return matches.Count switch
        {
            1 => Result.Ok(matches[0]),
            0 => Fail($"No competition called '{competition}' among the user's league and competitions (peers are read from their " +
                      $"clubs' squads). Use one of: {Describe(known)}."),
            _ => Fail($"'{competition}' matches several competitions: {Describe(matches)}. Use the full name.")
        };
    }

    private static string Describe(IEnumerable<CompetitionTeams> competitions)
    {
        return string.Join(", ", competitions.Select(c => $"{c.Name} ({c.Teams.Count.ToString(CultureInfo.InvariantCulture)} teams)"));
    }

    private static Result<CompetitionTeams> Fail(string message)
    {
        return Result.Fail<CompetitionTeams>(new ValidationError("competition", [message]));
    }

    private sealed record ClubsRead(List<PeerPlayer> Players, int Read, int FromCache, List<(string Club, string Reason)> Failed);

    // Each club's squad from the cache, or read now a few clubs at a time; a club the game can't answer for is left out
    // (and read again next time) rather than losing the others.
    private async Task<ClubsRead> ReadAsync(List<KnownTeam> clubs, DateOnly? date, CancellationToken cancellationToken)
    {
        var squads = new Dictionary<int, List<PeerPlayer>>();
        var failed = new List<(string, string)>();
        var cached = 0;
        var missing = new List<KnownTeam>();

        foreach (var club in clubs)
        {
            if (date is { } day && cache.Get(day, club.Id) is { } kept)
            {
                squads[club.Id] = kept;
                cached++;
            }
            else
            {
                missing.Add(club);
            }
        }

        foreach (var batch in missing.Chunk(ReadsAtOnce))
        {
            var reads = await Task.WhenAll(batch.Select(club => ReadClubAsync(club, cancellationToken)));

            foreach (var (club, players, reason) in reads)
            {
                if (players is null)
                {
                    failed.Add((club.Name, reason!));
                    continue;
                }

                squads[club.Id] = players;

                if (date is { } today)
                {
                    cache.Set(today, club.Id, players);
                }
            }
        }

        var all = clubs.Where(club => squads.ContainsKey(club.Id)).SelectMany(club => squads[club.Id]).DistinctBy(p => p.Id).ToList();
        return new ClubsRead(all, missing.Count - failed.Count, cached, failed);
    }

    private async Task<(KnownTeam Club, List<PeerPlayer>? Players, string? Reason)> ReadClubAsync(
        KnownTeam club, CancellationToken cancellationToken)
    {
        try
        {
            var squad = await gameClient.GetSquadAsync(club.Id, cancellationToken);

            return (club, squad.Select(player => new PeerPlayer(
                player.Id,
                player.Name,
                club.Id,
                club.Name,
                PositionGroups.Of(player),
                PositionGroups.Default(player),
                player.StatGroups?.Usage.Minutes ?? 0,
                player.StatGroups,
                player.Age,
                player.Contract,
                player.ClubWageUnanswered,
                player.AverageRating is > 0 ? player.AverageRating : null)).ToList(), null);
        }
        catch (GameUnavailableException exception)
        {
            return (club, null, exception.Message);
        }
    }

    private static PercentileReport Report(
        PercentilesQuery query, List<PoolRun> runs, List<string> warnings, PositionGroup? forced, int minMinutes, List<MetricSpec>? named,
        bool byLeague, CompetitionTeams peersOfExternal)
    {
        var first = runs.FirstOrDefault();
        var report = new PercentileReport
        {
            Competition = first?.Pool.Competition ?? string.Empty,
            Date = first?.Pool.Date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            FromCache = first is not null && first.Read.Read == 0 && first.Read.Failed.Count == 0,
            Teams = first?.Pool.Teams ?? 0,
            PlayersRead = first?.Pool.Players.Count ?? 0,
            MinMinutes = minMinutes
        };

        report.Warnings.AddRange(warnings);

        if (PercentileMetrics.AsksForAllanEffort(named))
        {
            report.Warnings.Add(PercentileMetrics.AllanEffortWarning);
        }

        foreach (var run in runs)
        {
            var (pool, read) = (run.Pool, run.Read);
            var prefix = runs.Count > 1 ? $"{pool.Competition}: " : string.Empty;

            report.Pools.Add(new PercentilePool
            {
                Competition = pool.Competition,
                Teams = pool.Teams,
                ClubsRead = pool.Teams - read.Failed.Count,
                PlayersRead = pool.Players.Count,
                FromCache = read.Read == 0 && read.Failed.Count == 0
            });

            if (read.Failed.Count > 0)
            {
                report.Warnings.Add(
                    $"{prefix}{pool.Teams - read.Failed.Count} of {pool.Teams} clubs read; the game didn't answer for {string.Join(", ", read.Failed.Select(f => f.Club))}. " +
                    "Their players are not among the peers: ask again to read them (the others are kept).");
            }

            // How much anyone has played: a cut above half of the most minutes in the pool leaves the early season's groups small.
            var most = pool.Players.Count == 0 ? 0 : pool.Players.Max(p => p.Minutes);

            if (minMinutes > 0 && minMinutes > most * 0.5)
            {
                report.Warnings.Add(
                    $"{prefix}The most minutes anyone has this season is {most}, so {minMinutes} leaves few peers: early in the season the groups " +
                    $"are small and a rate is noisy. Lower minMinutes (about {Math.Max(90, most / 2)}) and read the percentiles as rough.");
            }
        }

        var rankedRuns = new List<PoolRun>();
        var fromSquad = new List<string>();

        foreach (var id in query.Players)
        {
            PoolRun? run;
            PeerPlayer? player;

            // A player read from another squad of the club is ranked against the peers of the one league he is set against, with the
            // numbers just read with that squad: even when he is also in the first team (so in the league's pool), the pool is only
            // whom he is compared with, never where his own numbers come from.
            if (query.External?.FirstOrDefault(p => p.Id == id) is { } other)
            {
                run = runs.FirstOrDefault(r => ReferenceEquals(r.Competition, peersOfExternal));
                player = run is null ? null : PeerOf(other);
                fromSquad.Add(other.Name);

                // His season numbers weren't answered: that is unknown, not "0 minutes", and nothing is ranked from it.
                if (run is not null && other.StatGroups is null)
                {
                    report.Players.Add(new PlayerPercentiles
                    {
                        PlayerId = other.Id,
                        Name = other.Name,
                        Team = string.Empty,
                        PositionGroup = forced ?? PositionGroups.Default(other),
                        PositionGroups = PositionGroups.Of(other),
                        Competition = run.Pool.Competition,
                        Excluded = "The game didn't answer his season numbers (unread): unknown, not 0 minutes."
                    });
                    rankedRuns.Add(run);
                    continue;
                }
            }
            else
            {
                run = runs.FirstOrDefault(r => r.Pool.Players.Any(p => p.Id == id));
                player = run?.Pool.Players.First(p => p.Id == id);
            }

            if (run is null || player is null)
            {
                report.NotFound.Add(id);
                continue;
            }

            var ranked = Rank(player, run.Pool, forced, minMinutes, named, query.Composites);
            ranked.Competition = run.Pool.Competition;
            report.Players.Add(ranked);
            rankedRuns.Add(run);
        }

        if (fromSquad.Count > 0)
        {
            report.Warnings.Add(
                $"{fromSquad.Count} player(s) read from another squad of the club and ranked against the players of {peersOfExternal.Name}'s clubs (their first teams), " +
                "not against the peers of their own squad's league: the game doesn't say which division the squad plays in, and youth and reserve leagues often have no " +
                "detailed season numbers. Their minutes and level differ from the first teams', so read the percentiles as rough; a stat the game has no number for is unavailable, not zero.");
        }

        // By pool, not by name: two leagues can share a display name.
        var usedRuns = rankedRuns.Distinct().ToList();

        if (usedRuns.Count > 1)
        {
            report.Warnings.Add(
                $"The players are ranked against different leagues ({string.Join(", ", usedRuns.Select(r => r.Pool.Competition))}), each against the peers of his own: " +
                "percentiles of different leagues aren't comparable (the league's level and style set what a good number is).");
        }

        // A player already explained by a warning of his own (his league unreadable, too big, gone from his list) isn't named again.
        var unexplained = report.NotFound
            .Where(id => !report.Warnings.Any(w => w.Contains($"layer {id} isn't ranked", StringComparison.Ordinal)))
            .ToList();

        if (unexplained.Count > 0)
        {
            report.Warnings.Add(byLeague
                ? $"Not ranked: {string.Join(", ", unexplained)}. A player is ranked against the league of his club: the game has to " +
                  "find him (his club's squad, a scouting list, a competition's stats, or a search_database result) and his club to " +
                  "have a division of at most 40 teams. A free agent has no league; ask for a competition. A player the game lists only in a " +
                  "search that has since changed isn't found: run the search again, or ask for his league as the competition."
                : $"Not in the clubs of {runs[0].Pool.Competition}: {string.Join(", ", unexplained)}. Peers come from the clubs of one " +
                  "competition the user's league or competitions list; leave competition out to rank a player against his own league.");
        }

        return report;
    }

    // A player read from another squad: no club of the peers' league holds him, so he has no team in the pool (-1, as a reference's).
    internal static PeerPlayer PeerOf(Player player)
    {
        return new PeerPlayer(
            player.Id, player.Name, -1, string.Empty, PositionGroups.Of(player), PositionGroups.Default(player),
            player.StatGroups?.Usage.Minutes ?? 0, player.StatGroups, player.Age, player.Contract, player.ClubWageUnanswered,
            player.AverageRating is > 0 ? player.AverageRating : null);
    }

    private static PlayerPercentiles Rank(
        PeerPlayer player, PeerPool pool, PositionGroup? forced, int minMinutes, List<MetricSpec>? named, bool composites)
    {
        var group = forced ?? player.DefaultGroup;
        var result = new PlayerPercentiles
        {
            PlayerId = player.Id,
            Name = player.Name,
            Team = player.TeamName,
            PositionGroup = group,
            PositionGroups = player.Groups,
            Minutes = player.Minutes,
            Detailed = player.Detail?.Usage.Detailed
        };

        if (group is not { } peersGroup)
        {
            result.Excluded = "The game gave no positions for him: ask for a positionGroup.";
            return result;
        }

        if (player.Minutes < minMinutes || player.Minutes == 0)
        {
            result.Excluded = $"{player.Minutes} minutes this season, under the {minMinutes} asked for.";
            return result;
        }

        var peers = pool.Players.Where(p => p.Groups.Contains(peersGroup) && p.Minutes >= minMinutes && p.Minutes > 0 && p.Id != player.Id).ToList();
        result.Peers = peers.Count + 1;

        if (result.Peers < SmallGroup)
        {
            result.Note = $"Only {result.Peers} players who can play {peersGroup} have {minMinutes}+ minutes: read the percentiles as rough, " +
                          "or lower minMinutes.";
        }

        var specs = named ?? PercentileMetrics.DefaultsFor(peersGroup)
            .Concat(composites ? PercentileMetrics.CompositesFor(peersGroup) : [])
            .Select(key => PercentileMetrics.Resolve(key)!)
            .ToList();

        foreach (var spec in specs)
        {
            if (spec.Value(player, pool) is not { } value)
            {
                result.Unavailable.Add(spec.Key);
                continue;
            }

            var values = peers.Select(p => spec.Value(p, pool)).OfType<double>().Append(value).ToList();

            result.Metrics.Add(new PercentileMetric
            {
                Key = spec.Key,
                Group = spec.Group,
                Value = value,
                Percentile = values.Count >= MinPeers ? PercentileMath.Rank(values, value, spec.LowerIsBetter) : null,
                Median = PercentileMath.Median(values),
                N = values.Count,
                LowerIsBetter = spec.LowerIsBetter,
                Rough = values.Count < SmallGroup,
                AllEqual = values.All(v => Math.Abs(v - values[0]) <= 1e-9)
            });
        }

        return result;
    }
}
