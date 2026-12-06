using FootballManager.Application.Interfaces;
using FootballManager.Domain.Finances;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos;
using FootballManager.Infrastructure.Dtos.Finances;
using FootballManager.Infrastructure.Mappings;
using Mapster;

namespace FootballManager.Infrastructure.Clients;

// Reads the user's club's finances from the club record under the user's manager, with the user's manager and team as
// contexts (as the game's own screens read them: some values stay pending without). The finance screen's totals are
// read apart from the verified values, so a slow answer for them never holds the rest up.
internal sealed class FinancesBridgeClient(GameBridge bridge) : IFinancesGameClient
{
    private static readonly string[] Verified =
    [
        FinanceConstants.RemainingWageBudget, FinanceConstants.RemainingWageBudgetText, FinanceConstants.OriginalTransferBudget,
        FinanceConstants.OverallBalance, FinanceConstants.CurrentWageSpending, FinanceConstants.CommittedWageSpending,
        FinanceConstants.PurchasedTransferBudget, FinanceConstants.PurchasedWageBudget, FinanceConstants.LastYearFeesPaid,
        FinanceConstants.CanViewBudgets
    ];

    private static readonly string[] Totals =
    [
        FinanceConstants.TotalTransferBudget, FinanceConstants.RemainingTransferBudget, FinanceConstants.TotalWageBudget
    ];

    public async Task<ClubFinances> GetFinancesAsync(CancellationToken cancellationToken = default)
    {
        var main = bridge.GetRecordAsync<BridgeClubFinancesDto>(
            BridgeQuery.FromHuman().WithHumanAndTeam().Props(Verified), cancellationToken);
        var totals = bridge.GetRecordAsync<BridgeFinanceTotalsDto>(
            BridgeQuery.FromHuman().WithHumanAndTeam().Props(Totals), cancellationToken);

        await Task.WhenAll(main, totals);

        var mainRecord = await main;
        var totalsRecord = await totals;

        var finances = mainRecord.Values.Adapt<ClubFinances>();

        var read = totalsRecord.Values;
        finances.TransferBudget.Total = FinanceMoney.Of(read.TotalTransferBudget);
        finances.TransferBudget.Remaining = FinanceMoney.Of(read.RemainingTransferBudget);
        finances.WageBudget.Total = FinanceMoney.Of(read.TotalWageBudget);

        finances.Unanswered = Unanswered(mainRecord).Concat(Unanswered(totalsRecord)).Distinct().ToList();
        return finances;
    }

    private static IEnumerable<string> Unanswered<T>(BridgeRecordDto<T> record) where T : new()
    {
        return (record.Pending ?? []).Concat(record.Errors?.Keys ?? Enumerable.Empty<string>());
    }
}
