using FluentResults;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Domain.Finances;

namespace FootballManager.Application.Services;

public interface IFinancesService
{
    /// <summary>The user's club's finances: transfer and wage budgets, wage costs and balance. Reads only.</summary>
    Task<Result<ClubFinances>> GetFinancesAsync(CancellationToken cancellationToken = default);
}

public class FinancesService(IFinancesGameClient gameClient) : IFinancesService
{
    public async Task<Result<ClubFinances>> GetFinancesAsync(CancellationToken cancellationToken = default)
    {
        ClubFinances finances;

        try
        {
            finances = await gameClient.GetFinancesAsync(cancellationToken);
        }
        catch (GameUnavailableException exception)
        {
            return Result.Fail<ClubFinances>(new GameUnavailableError(exception.Message));
        }

        // The board hides the budgets from the user: the game's own screens show none, so none is given.
        if (finances.CanViewBudgets == false)
        {
            finances.TransferBudget = new TransferBudget();
            finances.WageBudget = new WageBudget();
            finances.Balance = null;
            finances.LastYearTransferFeesPaid = null;
            finances.Warnings.Add("The board doesn't let the user view the club's budgets (canViewBudgets is false): none is given.");

            return Result.Ok(finances);
        }

        if (finances.Unanswered.Count > 0)
        {
            finances.Warnings.Add($"The game didn't answer {string.Join(", ", finances.Unanswered)}: those values are null.");
        }

        if (finances.TransferBudget.Remaining is null)
        {
            finances.Warnings.Add("The remaining transfer budget couldn't be read: don't work it out from the initial budget, "
                                  + "which ignores what was already spent and sold.");
        }

        return Result.Ok(finances);
    }
}
