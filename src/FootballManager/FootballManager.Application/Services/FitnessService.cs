using FluentResults;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Domain.Players;

namespace FootballManager.Application.Services;

public interface IFitnessService
{
    /// <summary>The user's first team as the Medical Centre sees it, highest injury risk first. Reads only.</summary>
    Task<Result<SquadFitness>> GetFitnessAsync(CancellationToken cancellationToken = default);
}

public class FitnessService(IFitnessGameClient gameClient) : IFitnessService
{
    public async Task<Result<SquadFitness>> GetFitnessAsync(CancellationToken cancellationToken = default)
    {
        SquadFitness fitness;

        try
        {
            fitness = await gameClient.GetFitnessAsync(cancellationToken);
        }
        catch (GameUnavailableException exception)
        {
            return Result.Fail<SquadFitness>(new GameUnavailableError(exception.Message));
        }

        return Result.Ok(Ranked(fitness));
    }

    // Highest risk first, by the number (never by the game's text); players without a number last, then by name for a stable order.
    internal static SquadFitness Ranked(SquadFitness fitness)
    {
        var withoutRisk = fitness.Players.Count(player => player.InjuryRisk is null);

        var warnings = new List<string>(fitness.Warnings);

        if (fitness.Players.Count == 0)
        {
            warnings.Add("The game listed no players: it may be busy or have no save loaded; ask again in a moment.");
        }
        else if (withoutRisk > 0)
        {
            warnings.Add($"The game gave no injury risk number for {withoutRisk} player(s): they are listed last, and it doesn't mean the risk is low; ask again in a moment.");
        }

        return new SquadFitness
        {
            TeamName = fitness.TeamName,
            Players = fitness.Players
                .OrderByDescending(player => player.InjuryRisk.HasValue)
                .ThenByDescending(player => player.InjuryRisk ?? 0)
                .ThenBy(player => player.Name, StringComparer.CurrentCulture)
                .ToList(),
            Warnings = warnings
        };
    }
}
