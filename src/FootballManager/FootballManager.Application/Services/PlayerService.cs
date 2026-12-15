using FluentResults;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Domain.Players;

namespace FootballManager.Application.Services;

public interface IPlayerService
{
    /// <summary>
    /// Reads one player's profile from the running game, respecting fog of war: what the scouts know of him, his public
    /// bio and contract summary, and, only on request, attributes, season stats, the scout report and hidden ability.
    /// </summary>
    Task<Result<PlayerProfile>> GetPlayerAsync(
        int playerId,
        bool includeAttributes = true,
        bool includeStats = true,
        bool includeReport = true,
        bool includeHidden = false,
        CancellationToken cancellationToken = default);
}

public class PlayerService(IPlayerGameClient gameClient) : IPlayerService
{
    public async Task<Result<PlayerProfile>> GetPlayerAsync(
        int playerId,
        bool includeAttributes = true,
        bool includeStats = true,
        bool includeReport = true,
        bool includeHidden = false,
        CancellationToken cancellationToken = default)
    {
        if (playerId <= 0)
        {
            return Result.Fail<PlayerProfile>(new ValidationError("playerId", ["Player id must be a positive integer."]));
        }

        // Hidden values are never fetched unless asked for, so they can't leak into an answer by accident.
        var attributes = new List<AttributeDefinition>();

        if (includeAttributes)
        {
            attributes.AddRange(PlayerAttributes.Visible);
        }

        if (includeHidden)
        {
            attributes.AddRange(PlayerAttributes.Hidden);
        }

        PlayerProfile? profile;

        try
        {
            profile = await gameClient.GetPlayerAsync(
                playerId, attributes, includeHidden, includeStats, includeReport, cancellationToken);
        }
        catch (GameUnavailableException exception)
        {
            return Result.Fail<PlayerProfile>(new GameUnavailableError(exception.Message));
        }

        if (profile is null)
        {
            return Result.Fail<PlayerProfile>(new ValidationError("playerId",
                [$"Player {playerId} isn't in the user's squad, scouting lists, player search results, nor among the players " +
                 "the database search, get_competition_stats or get_expiring_contracts_by_league has listed: list him there " +
                 "first (search_database finds anyone)."]));
        }

        profile.HiddenDataMasked = includeHidden && !profile.HasHiddenValues;
        return Result.Ok(profile);
    }
}
