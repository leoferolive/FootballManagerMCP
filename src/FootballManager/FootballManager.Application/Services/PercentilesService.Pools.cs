using FluentResults;
using FootballManager.Application.Exceptions;
using FootballManager.Application.ResultErrors;

namespace FootballManager.Application.Services;

/// <summary>What a pool read gave: the players, the team context they are read in and what to tell the caller.</summary>
/// <param name="Pool">Every player read (of one competition, or of the leagues the players asked for play in); its team context is the league's.</param>
/// <param name="Competition">The competition's name, or the names of the leagues read, joined.</param>
/// <param name="FromCache">True when no club was read again.</param>
internal sealed record PoolRead(PeerPool Pool, string Competition, DateOnly? Date, bool FromCache, List<string> Warnings);

/// <summary>Reads the squads of competitions, for other services that rank or score players against them.</summary>
internal interface IPeerPoolReader
{
    /// <summary>All the players of one competition's clubs (the user's league when none is named).</summary>
    Task<Result<PoolRead>> ReadCompetitionAsync(string? competition, bool refresh, CancellationToken cancellationToken = default);

    /// <summary>The leagues the given players play in (as get_player_percentiles finds them), each read whole; the players are among them.</summary>
    Task<Result<PoolRead>> ReadLeaguesOfAsync(IReadOnlyList<int> players, bool refresh, CancellationToken cancellationToken = default);
}

public partial class PercentilesService
{
    async Task<Result<PoolRead>> IPeerPoolReader.ReadCompetitionAsync(string? competition, bool refresh, CancellationToken cancellationToken)
    {
        try
        {
            var found = Find(competition, await gameClient.GetCompetitionTeamsAsync(cancellationToken));

            if (found.IsFailed)
            {
                return found.ToResult<PoolRead>();
            }

            if (TooBig(found.Value) is { } big)
            {
                return big.ToResult<PoolRead>();
            }

            var date = await gameClient.GetGameDateAsync(cancellationToken);

            if (refresh)
            {
                cache.Clear();
            }

            var run = await ReadPoolAsync(found.Value, date, cancellationToken);
            var warnings = new List<string>();
            AddFailedClubs(warnings, run, prefix: string.Empty);
            return Result.Ok(new PoolRead(run.Pool, run.Pool.Competition, date, run.Read.Read == 0 && run.Read.Failed.Count == 0, warnings));
        }
        catch (GameUnavailableException exception)
        {
            return Result.Fail<PoolRead>(new GameUnavailableError(exception.Message));
        }
    }

    async Task<Result<PoolRead>> IPeerPoolReader.ReadLeaguesOfAsync(IReadOnlyList<int> players, bool refresh, CancellationToken cancellationToken)
    {
        try
        {
            var competitions = await gameClient.GetCompetitionTeamsAsync(cancellationToken);
            var own = Find(null, competitions);

            if (own.IsFailed)
            {
                return own.ToResult<PoolRead>();
            }

            var date = await gameClient.GetGameDateAsync(cancellationToken);

            if (refresh)
            {
                cache.Clear();
            }

            var runs = new List<PoolRun>();
            var warnings = new List<string>();
            var unanswered = await PoolsByLeagueAsync(new PercentilesQuery(players), own.Value, date, runs, warnings, cancellationToken);

            if (runs.Count == 0 && (unanswered || warnings.Any(w => w.Contains("Its players are not ranked", StringComparison.Ordinal))))
            {
                throw new GameUnavailableException(string.Join(' ', warnings));
            }

            foreach (var run in runs)
            {
                AddFailedClubs(warnings, run, runs.Count > 1 ? $"{run.Pool.Competition}: " : string.Empty);
            }

            // One pool of everyone read; team ids are the game's, so each league's team context stays valid in the merged one.
            var all = runs.SelectMany(run => run.Pool.Players).DistinctBy(p => p.Id).ToList();
            var rates = new Dictionary<int, double>();
            var attacking = new Dictionary<int, double>();
            var defensive = new Dictionary<int, double>();

            foreach (var run in runs)
            {
                foreach (var (team, rate) in run.Pool.TeamDefensiveActions)
                {
                    rates[team] = rate;
                }

                foreach (var (team, rate) in run.Pool.TeamAttackingActionsPerGame)
                {
                    attacking[team] = rate;
                }

                foreach (var (team, rate) in run.Pool.TeamCombinedDefensiveActionsPerGame)
                {
                    defensive[team] = rate;
                }
            }

            var name = runs.Count == 0 ? string.Empty : string.Join(" + ", runs.Select(run => run.Pool.Competition));
            var pool = new PeerPool(name, date, runs.Sum(run => run.Pool.Teams), all, rates, attacking, defensive);
            return Result.Ok(new PoolRead(pool, name, date, runs.Count > 0 && runs.All(run => run.Read.Read == 0 && run.Read.Failed.Count == 0), warnings));
        }
        catch (GameUnavailableException exception)
        {
            return Result.Fail<PoolRead>(new GameUnavailableError(exception.Message));
        }
    }

    private static void AddFailedClubs(List<string> warnings, PoolRun run, string prefix)
    {
        if (run.Read.Failed.Count > 0)
        {
            warnings.Add(
                $"{prefix}{run.Pool.Teams - run.Read.Failed.Count} of {run.Pool.Teams} clubs read; the game didn't answer for " +
                $"{string.Join(", ", run.Read.Failed.Select(f => f.Club))}. Their players are not in the pool: ask again to read them (the others are kept).");
        }
    }
}
