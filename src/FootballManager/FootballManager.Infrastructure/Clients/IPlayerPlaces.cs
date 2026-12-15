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

    /// <summary>
    /// As <see cref="PlacesOfAsync(IReadOnlyCollection{int}, CancellationToken)"/>, with what a source couldn't be read for (a
    /// recruitment focus the game no longer holds) added to <paramref name="warnings"/> instead of failing the lookup.
    /// </summary>
    Task<Dictionary<int, PlayerPlace>> PlacesOfAsync(
        IReadOnlyCollection<int> playerIds, List<string> warnings, CancellationToken cancellationToken = default)
    {
        return PlacesOfAsync(playerIds, cancellationToken);
    }

    /// <summary>
    /// Where the game's search box (search_database) holds this player, looked for there only, for a caller whose read under
    /// the place found first failed; null when it doesn't hold him (or this source can't look).
    /// </summary>
    Task<PlayerPlace?> PlaceInDatabaseSearchAsync(int playerId, CancellationToken cancellationToken = default)
    {
        return Task.FromResult<PlayerPlace?>(null);
    }
}
