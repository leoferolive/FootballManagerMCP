using FootballManager.Domain.Players;
using FootballManager.Domain.Teams;

namespace FootballManager.Application.Interfaces;

/// <summary>Reads other teams from the running game. Throws <see cref="Exceptions.GameUnavailableException"/> when it can't.</summary>
public interface ITeamsGameClient
{
    /// <summary>The teams the game can be asked about: the user's league, then every competition the user plays in.</summary>
    Task<List<KnownTeam>> GetTeamsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// The user's league and each competition of the user's fixtures with all of its teams. Unlike
    /// <see cref="GetTeamsAsync"/> (a team once, in the first competition listing it), a team is in every competition it plays.
    /// </summary>
    Task<List<CompetitionTeams>> GetCompetitionTeamsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// A club the game's search has listed (<see cref="IDatabaseSearchGameClient"/>), as itself or as a person's club,
    /// by its FM id: its first team. Null when no search has listed it.
    /// </summary>
    Task<KnownTeam?> GetSearchedTeamAsync(int clubId, CancellationToken cancellationToken = default);

    /// <summary>
    /// A team's season, by its FM id (one of <see cref="GetTeamsAsync"/>'s or <see cref="GetSearchedTeamAsync"/>'s),
    /// with its players' numbers for the <paramref name="statGroups"/> asked for besides the usual ones.
    /// </summary>
    Task<TeamSeason> GetSeasonAsync(
        int teamId, IReadOnlyCollection<PlayerStatGroup> statGroups, CancellationToken cancellationToken = default);

    /// <summary>
    /// A team's first-team players with their season numbers in every stat group and their positions, by the team's FM id
    /// (one of <see cref="GetTeamsAsync"/>'s). One read with the team as context (as get_team reads a squad, or the goals don't come), without the team's fixtures; the user's own team is put back after.
    /// </summary>
    Task<List<Player>> GetSquadAsync(int teamId, CancellationToken cancellationToken = default);

    /// <summary>The game's current date; null when the game doesn't say.</summary>
    Task<DateOnly?> GetGameDateAsync(CancellationToken cancellationToken = default);
}
