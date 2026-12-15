using FootballManager.Domain.Players;

namespace FootballManager.Application.Interfaces;

/// <summary>Reads a single player's profile from the running game.</summary>
public interface IPlayerGameClient
{
    /// <summary>
    /// The player's profile, found wherever the tools have listed him (the club's squad, the scouting lists, the
    /// player search, a competition's stats or squads, the game's search box), or null when none holds him. Only what is
    /// asked for is read: the <paramref name="attributes"/> given, the current and potential ability with
    /// <paramref name="includeAbility"/>, this season's numbers and the latest report.
    /// </summary>
    Task<PlayerProfile?> GetPlayerAsync(
        int playerId,
        IReadOnlyCollection<AttributeDefinition> attributes,
        bool includeAbility,
        bool includeStats,
        bool includeReport,
        CancellationToken cancellationToken = default);
}
