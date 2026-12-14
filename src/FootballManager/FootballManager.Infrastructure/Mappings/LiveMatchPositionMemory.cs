using FootballManager.Domain.Matches;
using FootballManager.Domain.Tactics;

namespace FootballManager.Infrastructure.Mappings;

/// <summary>Where a player of the user's side was last seen on the pitch, and at which match minute.</summary>
internal sealed record SeenPosition(TacticalPosition Position, int? Minute);

/// <summary>
/// The last position each of the user's players was seen on the pitch in, for the match in progress (#143). The game zeroes the
/// position of a player of the user's side as he leaves, and keeps no history, so the only source of "where he played" is what an
/// earlier read saw. One match only: a different match (or no match) empties it. Memory in this process, never persisted: a
/// player who left before the first read of the process (or of the match) was never seen. Safe for concurrent reads.
/// </summary>
internal sealed class LiveMatchPositionMemory
{
    // A match clock doesn't run back; this much of a drop is another match with the same key rather than a glitch.
    private const int ClockRegression = 10;

    private readonly object _gate = new();
    private string? _match;
    private int _lastMinute;
    private Dictionary<(string Side, string Name, int Number), SeenPosition> _seen = [];

    /// <summary>The identity of a match: both teams, kick-off (the time of day only, the game sends no date) and competition.</summary>
    public static string KeyOf(string? home, string? away, string? kickoff, string? competition) => $"{home}|{away}|{kickoff}|{competition}";

    /// <summary>Forgets everything: there is no match in progress.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            Reset(null);
        }
    }

    /// <summary>A copy of what was seen in this match; empties the memory first if the match is another one.</summary>
    public Dictionary<(string Side, string Name, int Number), SeenPosition> Snapshot(string match, int? minute)
    {
        lock (_gate)
        {
            if (_match != match || (minute is { } now && now + ClockRegression < _lastMinute))
            {
                Reset(match);
            }

            return new Dictionary<(string Side, string Name, int Number), SeenPosition>(_seen);
        }
    }

    /// <summary>Takes in the players of the user's side on the pitch with the position the game sent.</summary>
    public void Record(string match, LiveMatch read, IReadOnlyList<SubstituteRole>? substitutes = null)
    {
        var side = read.HumanSide switch { Venue.Home => ("home", read.Home), Venue.Away => ("away", read.Away), _ => (null, null) };

        if (side.Item1 is not { } name || side.Item2 is not { Players.Count: > 0 } team)
        {
            return;
        }

        lock (_gate)
        {
            if (_match != match)
            {
                Reset(match);
            }

            // A name with its squad number twice on the side (a number the game didn't send is 0) can't tell whose position it is.
            var once = team.Players.GroupBy(player => (player.Name, player.SquadNumber)).Where(group => group.Count() == 1).Select(group => group.Key).ToHashSet();

            foreach (var player in team.Players.Where(player => player.Status == LivePlayerStatus.OnPitch && player.Position is not null
                && player.PositionFrom is null && once.Contains((player.Name, player.SquadNumber))))
            {
                // A substitute's own row (read apart) names the position he plays in possession, where the numbers row can disagree.
                var own = LiveMatches.SubstituteOf(substitutes, player)?.Role.Position;

                _seen[(name, player.Name, player.SquadNumber)] = new SeenPosition(own ?? player.Position!, read.Minute);
            }

            _lastMinute = Math.Max(_lastMinute, read.Minute ?? 0);
        }
    }

    private void Reset(string? match)
    {
        _match = match;
        _lastMinute = 0;
        _seen = [];
    }
}
