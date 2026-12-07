using FootballManager.Domain.History;

namespace FootballManager.Application.Interfaces;

/// <summary>
/// Reads players' past seasons through the game. Throws <see cref="Exceptions.GameUnavailableException"/> when the
/// game can't be reached.
/// </summary>
public interface IPlayerHistoryGameClient
{
    /// <summary>
    /// The newest <paramref name="seasons"/> seasons (a year counts once however many clubs the player had in it) of each
    /// player, by FM id; an id the plugin can't reach (not in the squad, the scouting lists, a search or a competition's
    /// stats the user has listed) is in <see cref="PlayerHistoryReport.NotFound"/>. With <paramref name="leagueOnly"/>
    /// false each season also has a line per kind of competition.
    /// </summary>
    Task<PlayerHistoryReport> GetHistoryAsync(
        IReadOnlyCollection<int> playerIds, int seasons, bool leagueOnly, CancellationToken cancellationToken = default);
}
