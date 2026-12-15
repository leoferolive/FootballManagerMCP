using FluentResults;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Domain.Teams;

namespace FootballManager.Application.Services;

public interface IOppositionService
{
    /// <summary>
    /// The opposition report of a team, named as the game writes it or by its FM id, with the optional sections named in
    /// <paramref name="include"/> (<see cref="OppositionSectionNames"/>). Reads only.
    /// </summary>
    Task<Result<OppositionReport>> GetReportAsync(
        string team, IReadOnlyCollection<string>? include = null, CancellationToken cancellationToken = default);
}

public class OppositionService(ITeamsGameClient teams, IOppositionGameClient gameClient) : IOppositionService
{
    public async Task<Result<OppositionReport>> GetReportAsync(
        string team, IReadOnlyCollection<string>? include = null, CancellationToken cancellationToken = default)
    {
        var sections = OppositionSectionNames.Parse(include);

        if (sections.IsFailed)
        {
            return sections.ToResult<OppositionReport>();
        }

        try
        {
            var found = await ResolveAsync(team, cancellationToken);

            return found.IsFailed
                ? found.ToResult<OppositionReport>()
                : Result.Ok(await gameClient.GetOppositionReportAsync(found.Value.Id, sections.Value, cancellationToken));
        }
        catch (GameUnavailableException exception)
        {
            return Result.Fail<OppositionReport>(new GameUnavailableError(exception.Message));
        }
    }

    // The same lookup as get_team: the user's league and competitions by name or id, then any club the database search listed.
    private async Task<Result<KnownTeam>> ResolveAsync(string team, CancellationToken cancellationToken)
    {
        var found = TeamsService.Find(team, await teams.GetTeamsAsync(cancellationToken));

        if (found.IsFailed
            && int.TryParse(team, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var id)
            && await teams.GetSearchedTeamAsync(id, cancellationToken) is { } searched)
        {
            return Result.Ok(searched);
        }

        return found;
    }
}
