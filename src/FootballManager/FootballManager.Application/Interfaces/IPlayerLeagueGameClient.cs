using FootballManager.Domain.Teams;

namespace FootballManager.Application.Interfaces;

/// <summary>Finds the league of a player the user may not play against (a scouted one), through his club.</summary>
public interface IPlayerLeagueGameClient
{
    /// <summary>
    /// The division of the player's club with every team of it (made readable by <see cref="ITeamsGameClient.GetSquadAsync"/>
    /// at once: read the squads before asking for another player, which can move the game's search). Null when the player
    /// can't be found, has no club (a free agent) or his club has no division. Throws
    /// <see cref="Exceptions.GameUnavailableException"/> when the game can't answer.
    /// </summary>
    Task<CompetitionTeams?> GetLeagueOfPlayerAsync(int playerId, CancellationToken cancellationToken = default);
}
