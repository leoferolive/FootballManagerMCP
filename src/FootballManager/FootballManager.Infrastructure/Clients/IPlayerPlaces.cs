namespace FootballManager.Infrastructure.Clients;

/// <summary>Where players are in the game, as the scouting client finds them, for clients that read more of a player than a flag.</summary>
internal interface IPlayerPlaces
{
    /// <summary>
    /// Where each of these players is (a path to him through a list holding him), looked for as the scouting client does
    /// (the club's squad, the scouting lists, the player search, a competition's stats, the game's search box); an id none
    /// holds is left out. The last resort, the game's search box, can retype a search_database query already there (a /set
    /// through the write guard), so a read through it changes screen state; an older plugin's guard may refuse that retype.
    /// </summary>
    Task<Dictionary<int, PlayerPlace>> PlacesOfAsync(IReadOnlyCollection<int> playerIds, CancellationToken cancellationToken = default);
}
