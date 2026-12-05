using FootballManager.Domain.Players;

namespace FootballManager.Application.Services;

/// <summary>A player of a competition's squads, with what's needed to rank him.</summary>
internal sealed record PeerPlayer(
    int Id, string Name, int TeamId, string TeamName, List<PositionGroup> Groups, int Minutes, PlayerSeasonDetail? Detail)
{
    public PositionGroup? Primary => Groups.Count == 0 ? null : Groups[0];
}

/// <summary>Every player of a competition's squads, read once on a game date.</summary>
internal sealed class PeerPool
{
    public PeerPool(string competition, DateOnly? date, int teams, List<PeerPlayer> players)
    {
        Competition = competition;
        Date = date;
        Teams = teams;
        Players = players;
        TeamDefensiveActions = TeamRates(players);
    }

    public string Competition { get; }
    public DateOnly? Date { get; }
    public int Teams { get; }
    public List<PeerPlayer> Players { get; }

    /// <summary>
    /// Each team's defensive actions per 90 (tackles won + interceptions + blocks + clearances) over its outfield players,
    /// weighted by minutes: what a team's typical outfield player does, which sets the style the player's own is read against.
    /// </summary>
    public Dictionary<int, double> TeamDefensiveActions { get; }

    private static Dictionary<int, double> TeamRates(List<PeerPlayer> players)
    {
        return players
            .Where(p => p.Primary != PositionGroup.GK && p.Minutes > 0 && PercentileMetrics.DefensiveActions(p) is not null)
            .GroupBy(p => p.TeamId)
            .ToDictionary(
                team => team.Key,
                team => team.Sum(p => PercentileMetrics.DefensiveActions(p)!.Value * p.Minutes) / team.Sum(p => p.Minutes));
    }
}

/// <summary>
/// The pools read so far, for the game date they were read on: the numbers only change when the game moves on, so a
/// second request the same day doesn't read the league again. A new date drops them all.
/// </summary>
public sealed class PeerPoolCache
{
    private const int MaxPools = 6;
    private readonly object _gate = new();
    private readonly Dictionary<string, PeerPool> _pools = [];
    private DateOnly? _date;

    internal PeerPool? Get(string competition, DateOnly date)
    {
        lock (_gate)
        {
            return _date == date && _pools.TryGetValue(competition, out var pool) ? pool : null;
        }
    }

    internal void Set(PeerPool pool, DateOnly date)
    {
        lock (_gate)
        {
            if (_date != date || _pools.Count >= MaxPools)
            {
                _pools.Clear();
            }

            _date = date;
            _pools[pool.Competition] = pool;
        }
    }
}
