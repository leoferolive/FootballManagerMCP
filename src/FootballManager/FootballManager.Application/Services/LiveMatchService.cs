using FluentResults;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Domain.Matches;

namespace FootballManager.Application.Services;

public interface ILiveMatchService
{
    Task<Result<LiveMatch>> GetLiveMatchAsync(bool includePlayers = true, CancellationToken cancellationToken = default);
}

public class LiveMatchService(ILiveMatchGameClient gameClient) : ILiveMatchService
{
    public async Task<Result<LiveMatch>> GetLiveMatchAsync(bool includePlayers = true, CancellationToken cancellationToken = default)
    {
        try
        {
            var match = await gameClient.GetLiveMatchAsync(includePlayers, cancellationToken);

            // A light poll isn't given the players (the client doesn't read them); this keeps it so whatever the client did.
            if (!includePlayers)
            {
                match.Home?.Players.Clear();
                match.Away?.Players.Clear();
            }

            return Result.Ok(match);
        }
        catch (GameUnavailableException exception)
        {
            return Result.Fail<LiveMatch>(new GameUnavailableError(exception.Message));
        }
    }
}
