using FluentResults;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Domain.Promises;

namespace FootballManager.Application.Services;

public interface IPromisesService
{
    /// <summary>The promises made to players and others, and the squad's concerns when asked for. Reads only.</summary>
    Task<Result<PromiseReport>> GetPromisesAsync(bool includeCompleted, bool includeConcerns, CancellationToken cancellationToken = default);
}

public class PromisesService(IPromisesGameClient gameClient) : IPromisesService
{
    public async Task<Result<PromiseReport>> GetPromisesAsync(bool includeCompleted, bool includeConcerns, CancellationToken cancellationToken = default)
    {
        PromiseReport report;

        try
        {
            report = await gameClient.GetPromisesAsync(includeCompleted, includeConcerns, cancellationToken);
        }
        catch (GameUnavailableException exception)
        {
            return Result.Fail<PromiseReport>(new GameUnavailableError(exception.Message));
        }

        return Result.Ok(report);
    }
}
