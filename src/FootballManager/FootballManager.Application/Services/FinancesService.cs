using FluentResults;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Domain.Finances;

namespace FootballManager.Application.Services;

public interface IFinancesService
{
    /// <summary>The user's club's finances: transfer and wage budgets, wage costs and balance. Reads only.</summary>
    /// <param name="includeDetails">Also read the income and spending lines, debts, transfer clauses, wages per squad status and projections (two more reads).</param>
    Task<Result<ClubFinances>> GetFinancesAsync(bool includeDetails = false, CancellationToken cancellationToken = default);
}

public class FinancesService(IFinancesGameClient gameClient) : IFinancesService
{
    public async Task<Result<ClubFinances>> GetFinancesAsync(bool includeDetails = false, CancellationToken cancellationToken = default)
    {
        ClubFinances finances;

        try
        {
            finances = await gameClient.GetFinancesAsync(cancellationToken);

            if (includeDetails)
            {
                await gameClient.AddDetailsAsync(finances, cancellationToken);
            }
        }
        catch (GameUnavailableException exception)
        {
            return Result.Fail<ClubFinances>(new GameUnavailableError(exception.Message));
        }

        // Asked and answered false: the board hides the budgets, as the game's recruitment budget screen. Only the budgets
        // are blanked (the transfer budget, and the wage budget's total, remaining and purchased); the balance and what the
        // wages cost stay. Whether the game hides exactly these is to be confirmed live. An unanswered permission (left
        // out of the answer) is treated as visible.
        if (finances.CanViewBudgets == false)
        {
            finances.TransferBudget = new TransferBudget();
            finances.WageBudget = new WageBudget
            {
                CurrentSpending = finances.WageBudget.CurrentSpending,
                CommittedSpending = finances.WageBudget.CommittedSpending,
                // What includeDetails read from the wages screen is not the budget: it stays.
                UsedPercentage = finances.WageBudget.UsedPercentage,
                NextSeasonBudget = finances.WageBudget.NextSeasonBudget,
                BySquadStatus = finances.WageBudget.BySquadStatus
            };
            finances.Warnings.Add("The board doesn't let the user view the club's budgets (canViewBudgets is false): the transfer "
                                  + "and wage budgets are left out.");

            // The details' paths (not the budget's "Club.*" ones) the game left unanswered still need saying.
            var detailsUnanswered = finances.Unanswered.Where(path => !path.StartsWith("Club.", StringComparison.Ordinal)).ToList();

            if (detailsUnanswered.Count > 0)
            {
                finances.Warnings.Add($"The game didn't answer: {string.Join(", ", detailsUnanswered)}; those values are left out.");
            }

            return Result.Ok(finances);
        }

        var unanswered = finances.Unanswered.Where(path => path != RemainingTransferPath).Select(Label).ToList();

        if (unanswered.Count > 0)
        {
            finances.Warnings.Add($"The game didn't answer: {string.Join(", ", unanswered)}; those values are left out.");
        }

        if (finances.TransferBudget.Remaining is null)
        {
            finances.Warnings.Add("The remaining transfer budget couldn't be read (the game left it unanswered): don't work it out "
                                  + "from the initial budget, which ignores what was already spent and sold.");
        }

        else
        {
            finances.Warnings.Add("The remaining transfer budget (the club's current transfer budget) is not yet confirmed against the "
                                  + "finance screen with a non-zero value: check it there before relying on it.");
        }

        return Result.Ok(finances);
    }

    private const string RemainingTransferPath = "Club.TransferBudget";

    // What the user knows each value as, with the game's own path where it helps to trace it.
    private static string Label(string path) => path switch
    {
        "Club.WageBudget" => $"the total wage budget ({path})",
        "Club.TransferBudget" => $"the remaining transfer budget ({path})",
        "Club.RemainingWageBudget" or "Club.RemainingWageBudgetWithText" => $"the remaining wage budget ({path})",
        "Club.OriginalTransferBudget" => $"the initial transfer budget ({path})",
        "Club.OverallBalance" => $"the balance ({path})",
        "Club.CurrentWageSpending" => $"the current wage spending ({path})",
        "Club.CommittedWageSpending" => $"the committed wage spending ({path})",
        "Club.HumanPurchasedTransferBudget" or "Club.HumanPurchasedWageBudget" => $"the purchased budget ({path})",
        "Club.LastYearTransferStatsFeesPaid" => $"last year's transfer fees ({path})",
        "Club.CanViewRecruitmentBudgets" => $"whether budgets are visible ({path})",
        _ => path
    };
}
