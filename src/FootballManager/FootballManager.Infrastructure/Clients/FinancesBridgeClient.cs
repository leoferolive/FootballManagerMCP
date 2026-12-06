using FootballManager.Application.Interfaces;
using FootballManager.Domain.Finances;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos.Finances;
using Mapster;

namespace FootballManager.Infrastructure.Clients;

// Reads the user's club's finances from the club record under the user's manager, with the user's manager and team as
// contexts (as the game's own screens read them: some values stay pending without). One read: the plugin resolves a
// pending path by binding it after a quiet period, so a separate read for the less certain paths would wait just as long.
internal sealed class FinancesBridgeClient(GameBridge bridge) : IFinancesGameClient
{
    private static readonly string[] Paths =
    [
        FinanceConstants.RemainingWageBudget, FinanceConstants.RemainingWageBudgetText, FinanceConstants.OriginalTransferBudget,
        FinanceConstants.OverallBalance, FinanceConstants.CurrentWageSpending, FinanceConstants.CommittedWageSpending,
        FinanceConstants.PurchasedTransferBudget, FinanceConstants.PurchasedWageBudget, FinanceConstants.LastYearFeesPaid,
        FinanceConstants.CanViewBudgets, FinanceConstants.TotalTransferBudget, FinanceConstants.RemainingTransferBudget,
        FinanceConstants.TotalWageBudget
    ];

    public async Task<ClubFinances> GetFinancesAsync(CancellationToken cancellationToken = default)
    {
        var record = await bridge.GetRecordAsync<BridgeClubFinancesDto>(
            BridgeQuery.FromHuman().WithHumanAndTeam().Props(Paths), cancellationToken);

        var finances = record.Values.Adapt<ClubFinances>();
        finances.Unanswered = (record.Pending ?? []).Concat(record.Errors?.Keys ?? Enumerable.Empty<string>()).Distinct().ToList();
        return finances;
    }
}
