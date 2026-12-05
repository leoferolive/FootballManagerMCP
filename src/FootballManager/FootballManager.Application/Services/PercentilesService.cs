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
}

/// <param name="Players">FM ids of the players to rank (1 to <see cref="PercentilesService.MaxPlayers"/>).</param>
/// <param name="Competition">The competition whose clubs are the peers, as get_team names it; null for the user's league.</param>
/// <param name="PositionGroup">The group to rank in; null for the group each player is listed in first.</param>
/// <param name="MinMinutes">Peers (and the player) need this many season minutes; null for <see cref="PercentilesService.DefaultMinMinutes"/>.</param>
/// <param name="Metrics">Stat keys and composites to rank; null for the group's defaults.</param>
/// <param name="Composites">Add the group's composites to the default stats.</param>
public sealed record PercentilesQuery(
    IReadOnlyList<int> Players,
    string? Competition = null,
    string? PositionGroup = null,
    int? MinMinutes = null,
    IReadOnlyList<string>? Metrics = null,
    bool Composites = false);

// The peers are the players of a competition's clubs: each squad is one read (all stat groups, so any stat can be ranked
// from one pool), the clubs read a few at a time, and the whole pool is kept for the game date. A player's percentile in a
// stat is the share of his position group's players (with the minutes) that he beats, ties counting half.
public class PercentilesService(ITeamsGameClient gameClient, PeerPoolCache cache) : IPercentilesService
{
    public const int MaxPlayers = 10;
    public const int MaxMetrics = 30;
    public const int DefaultMinMinutes = 900;
    public const int MaxMinMinutes = 5000;

    /// <summary>More clubs than any league has; a cup or continental competition's team list can run past it.</summary>
    public const int MaxTeams = 40;

    /// <summary>Under this many peers with a stat, a percentile isn't given.</summary>
    public const int MinPeers = 5;

    private const int SmallGroup = 10;
    private const int ReadsAtOnce = 4;

    private static readonly PositionGroup[] Groups = Enum.GetValues<PositionGroup>();

    public async Task<Result<PercentileReport>> GetPercentilesAsync(PercentilesQuery query, CancellationToken cancellationToken = default)
    {
        var checkedQuery = Check(query);

        if (checkedQuery.IsFailed)
        {
            return checkedQuery.ToResult<PercentileReport>();
        }

        var (group, minutes, metrics) = checkedQuery.Value;

        try
        {
            var teams = await gameClient.GetTeamsAsync(cancellationToken);
            var competition = Find(query.Competition, teams);

            if (competition.IsFailed)
            {
                return competition.ToResult<PercentileReport>();
            }

            var (name, clubs) = competition.Value;

            if (clubs.Count > MaxTeams)
            {
                return Result.Fail<PercentileReport>(new ValidationError(
                    "competition",
                    [$"{name} has {clubs.Count} teams, more than the {MaxTeams} that can be read in one request. Ask for a league."]));
            }

            var date = await gameClient.GetGameDateAsync(cancellationToken);
            var pool = date is { } day ? cache.Get(name, day) : null;
            var fromCache = pool is not null;

            if (pool is null)
            {
                pool = await ReadAsync(name, date, clubs, cancellationToken);

                if (date is { } today)
                {
                    cache.Set(pool, today);
                }
            }

            return Result.Ok(Report(query, pool, fromCache, group, minutes, metrics));
        }
        catch (GameUnavailableException exception)
        {
            return Result.Fail<PercentileReport>(new GameUnavailableError(exception.Message));
        }
    }

    private static Result<(PositionGroup? Group, int Minutes, List<MetricSpec>? Metrics)> Check(PercentilesQuery query)
    {
        var errors = new List<ValidationError>();
        PositionGroup? group = null;
        List<MetricSpec>? metrics = null;

        if (query.Players.Count is 0 or > MaxPlayers || query.Players.Any(id => id <= 0) || query.Players.Distinct().Count() != query.Players.Count)
        {
            errors.Add(new ValidationError("players", [$"Give 1 to {MaxPlayers} different FM player ids."]));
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

            if (keys.Count > MaxMetrics)
            {
                errors.Add(new ValidationError("metrics", [$"Ask for at most {MaxMetrics} metrics."]));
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
    internal static Result<(string Name, List<KnownTeam> Teams)> Find(string? competition, List<KnownTeam> teams)
    {
        var known = teams.DistinctBy(t => t.Id).GroupBy(t => t.Competition).ToList();

        if (known.Count == 0)
        {
            return Fail("The game lists no teams to rank against.");
        }

        if (string.IsNullOrWhiteSpace(competition))
        {
            return Result.Ok((known[0].Key, known[0].ToList()));
        }

        var wanted = GameNames.Normalise(competition);
        var matches = known.Where(g => GameNames.Normalise(g.Key) == wanted).ToList();

        if (matches.Count == 0)
        {
            matches = known.Where(g => GameNames.Normalise(g.Key).Contains(wanted)).ToList();
        }

        return matches.Count switch
        {
            1 => Result.Ok((matches[0].Key, matches[0].ToList())),
            0 => Fail($"No competition called '{competition}' among the user's league and competitions (peers are read from their " +
                      $"clubs' squads). Use one of: {Describe(known)}."),
            _ => Fail($"'{competition}' matches several competitions: {Describe(matches)}. Use the full name.")
        };
    }

    private static string Describe(IEnumerable<IGrouping<string, KnownTeam>> competitions)
    {
        return string.Join(", ", competitions.Select(g => $"{g.Key} ({g.Count().ToString(CultureInfo.InvariantCulture)} teams)"));
    }

    private static Result<(string Name, List<KnownTeam> Teams)> Fail(string message)
    {
        return Result.Fail<(string, List<KnownTeam>)>(new ValidationError("competition", [message]));
    }

    private async Task<PeerPool> ReadAsync(string competition, DateOnly? date, List<KnownTeam> clubs, CancellationToken cancellationToken)
    {
        var players = new List<PeerPlayer>();

        foreach (var batch in clubs.Chunk(ReadsAtOnce))
        {
            var squads = await Task.WhenAll(batch.Select(club => gameClient.GetSquadAsync(club.Id, cancellationToken)));

            for (var i = 0; i < batch.Length; i++)
            {
                players.AddRange(squads[i].Select(player => new PeerPlayer(
                    player.Id,
                    player.Name,
                    batch[i].Id,
                    batch[i].Name,
                    PositionGroups.Of(player),
                    player.StatGroups?.Usage.Minutes ?? 0,
                    player.StatGroups)));
            }
        }

        return new PeerPool(competition, date, clubs.Count, players);
    }

    private static PercentileReport Report(
        PercentilesQuery query, PeerPool pool, bool fromCache, PositionGroup? forced, int minMinutes, List<MetricSpec>? named)
    {
        var report = new PercentileReport
        {
            Competition = pool.Competition,
            Date = pool.Date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            FromCache = fromCache,
            Teams = pool.Teams,
            PlayersRead = pool.Players.Count,
            MinMinutes = minMinutes
        };

        var eligible = pool.Players.Count(p => p.Minutes >= minMinutes && p.Minutes > 0);

        if (pool.Players.Count > 0 && eligible < pool.Players.Count * 0.4)
        {
            report.Warnings.Add(
                $"Only {eligible} of the {pool.Players.Count} players have {minMinutes}+ minutes: early in the season the groups are " +
                "small and a rate is noisy. Lower minMinutes (about 450, or 270 in the first weeks) and read the percentiles as rough.");
        }

        foreach (var id in query.Players)
        {
            if (pool.Players.FirstOrDefault(p => p.Id == id) is not { } player)
            {
                report.NotFound.Add(id);
                continue;
            }

            report.Players.Add(Rank(player, pool, forced, minMinutes, named, query.Composites));
        }

        if (report.NotFound.Count > 0)
        {
            report.Warnings.Add(
                $"Not in the clubs of {pool.Competition}: {string.Join(", ", report.NotFound)}. Peers come from the clubs of one " +
                "competition the user's league or competitions list; ask for the competition the player plays in.");
        }

        return report;
    }

    private static PlayerPercentiles Rank(
        PeerPlayer player, PeerPool pool, PositionGroup? forced, int minMinutes, List<MetricSpec>? named, bool composites)
    {
        var group = forced ?? player.Primary;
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

        var peers = pool.Players.Where(p => p.Primary == peersGroup && p.Minutes >= minMinutes && p.Minutes > 0 && p.Id != player.Id).ToList();
        result.Peers = peers.Count + 1;

        if (result.Peers < SmallGroup)
        {
            result.Note = $"Only {result.Peers} players in the group have {minMinutes}+ minutes: read the percentiles as rough, " +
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
                LowerIsBetter = spec.LowerIsBetter
            });
        }

        return result;
    }
}
