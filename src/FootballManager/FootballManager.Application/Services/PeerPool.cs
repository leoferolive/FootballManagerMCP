using FootballManager.Domain.Players;

namespace FootballManager.Application.Services;

/// <summary>A player of a competition's squads, with what's needed to rank him.</summary>
internal sealed record PeerPlayer(
    int Id, string Name, int TeamId, string TeamName, List<PositionGroup> Groups, PositionGroup? DefaultGroup, int Minutes,
    PlayerSeasonDetail? Detail, int? Age = null, PlayerContract? Contract = null, bool ClubWageUnanswered = false, double? AverageRating = null);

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
        TeamAttackingActionsPerGame = TeamPerGame(players, PercentileMetrics.CombinedAttackingActions);
        TeamCombinedDefensiveActionsPerGame = TeamPerGame(players, PercentileMetrics.CombinedDefensiveActions);
    }

    /// <summary>A pool whose team context (the three team dictionaries) is given: a subset of players read from a wider pool, or none for a list.</summary>
    public PeerPool(
        string competition, DateOnly? date, int teams, List<PeerPlayer> players, Dictionary<int, double> teamDefensiveActions,
        Dictionary<int, double> teamAttackingActionsPerGame, Dictionary<int, double> teamCombinedDefensiveActionsPerGame)
    {
        Competition = competition;
        Date = date;
        Teams = teams;
        Players = players;
        TeamDefensiveActions = teamDefensiveActions;
        TeamAttackingActionsPerGame = teamAttackingActionsPerGame;
        TeamCombinedDefensiveActionsPerGame = teamCombinedDefensiveActionsPerGame;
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

    /// <summary>
    /// Each team's combined attacking actions in a match (passes + crosses + shots by all its players), the whole team's
    /// total over its matches: what the player's own per-90 figure is a share of.
    /// </summary>
    public Dictionary<int, double> TeamAttackingActionsPerGame { get; }

    /// <summary>Each team's combined defensive actions (tackles attempted + blocks + clearances + interceptions) in a match.</summary>
    public Dictionary<int, double> TeamCombinedDefensiveActionsPerGame { get; }

    // The season total of an action is its per-90 rate x minutes / 90; the team's matches are all its players' minutes
    // over the 11 x 90 a match gives them (a match of extra time or a red card is rounded to that). Only players with
    // the number count, in both sums, so a player the game didn't track leaves his share out of both.
    private static Dictionary<int, double> TeamPerGame(List<PeerPlayer> players, Func<PeerPlayer, double?> rate)
    {
        return players
            .Where(p => p.Minutes > 0 && rate(p) is not null)
            .GroupBy(p => p.TeamId)
            .ToDictionary(
                team => team.Key,
                team => team.Sum(p => rate(p)!.Value * p.Minutes / 90) / (team.Sum(p => p.Minutes) / 990.0));
    }

    private static Dictionary<int, double> TeamRates(List<PeerPlayer> players)
    {
        return players
            .Where(p => p.DefaultGroup != PositionGroup.GK && p.Minutes > 0 && PercentileMetrics.DefensiveActions(p) is not null)
            .GroupBy(p => p.TeamId)
            .ToDictionary(
                team => team.Key,
                team => team.Sum(p => PercentileMetrics.DefensiveActions(p)!.Value * p.Minutes) / team.Sum(p => p.Minutes));
    }
}

/// <summary>
/// The squads read so far, by club, for the game date they were read on: the numbers only change when the game moves on,
/// so a second request the same day doesn't read them again, and one that failed halfway resumes with the clubs it
/// missed. A new date drops them all, and so does a refresh.
/// </summary>
public sealed class PeerPoolCache
{
    private readonly object _gate = new();
    private readonly Dictionary<int, List<PeerPlayer>> _clubs = [];
    private DateOnly? _date;

    internal List<PeerPlayer>? Get(DateOnly date, int clubId)
    {
        lock (_gate)
        {
            return _date == date && _clubs.TryGetValue(clubId, out var players) ? players : null;
        }
    }

    internal void Set(DateOnly date, int clubId, List<PeerPlayer> players)
    {
        lock (_gate)
        {
            if (_date != date)
            {
                _clubs.Clear();
            }

            _date = date;
            _clubs[clubId] = players;
        }
    }

    internal void Clear()
    {
        lock (_gate)
        {
            _clubs.Clear();
            _date = null;
        }
    }
}
