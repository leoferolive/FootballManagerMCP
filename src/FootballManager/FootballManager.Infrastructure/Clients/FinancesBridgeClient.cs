using FootballManager.Application.Interfaces;
using FootballManager.Domain.Finances;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos;
using FootballManager.Infrastructure.Dtos.Finances;
using FootballManager.Infrastructure.Mappings;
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
        FinanceConstants.CanViewBudgets, FinanceConstants.RemainingTransferBudget, FinanceConstants.TotalWageBudget
    ];

    public async Task<ClubFinances> GetFinancesAsync(CancellationToken cancellationToken = default)
    {
        var record = await bridge.GetRecordAsync<BridgeClubFinancesDto>(
            BridgeQuery.FromHuman().WithHumanAndTeam().Props(Paths), cancellationToken);

        var finances = record.Values.Adapt<ClubFinances>();
        finances.Unanswered = (record.Pending ?? []).Concat(record.Errors?.Keys ?? Enumerable.Empty<string>()).Distinct().ToList();
        return finances;
    }

    // The finance screens beyond the budgets, in one read of the club and its transfer clauses screen in one list. The game
    // answers a session's first read of them mostly pending, as it builds the screens' data; a second read answers.
    public async Task AddDetailsAsync(ClubFinances finances, CancellationToken cancellationToken = default)
    {
        var detailsRead = ReadDetailsAsync(cancellationToken);
        var clausesRead = ClausesAsync(cancellationToken);
        await Task.WhenAll(detailsRead, clausesRead);

        var details = await detailsRead;
        var clauses = await clausesRead;

        if (details.Pending is { Count: > 0 })
        {
            details = await ReadDetailsAsync(cancellationToken);
        }

        if (clauses.Items.Any(row => row.Pending is { Count: > 0 } || row.Errors is { Count: > 0 }))
        {
            clauses = await ClausesAsync(cancellationToken);
        }

        FinanceRows.AddDetails(finances, details.Values, clauses.Items.Select(row => row.Values));

        // What the game still left out after the second read, so the answer can say it is incomplete.
        finances.Unanswered = finances.Unanswered
            .Concat(details.Pending ?? [])
            .Concat(details.Errors?.Keys ?? Enumerable.Empty<string>())
            .Concat(GameBridge.Unanswered(clauses).Select(path => $"{FinanceConstants.ClausePlayers}.{path}"))
            .Distinct()
            .ToList();
    }

    private Task<BridgeRecordDto<BridgeFinanceDetailsDto>> ReadDetailsAsync(CancellationToken cancellationToken)
    {
        return bridge.GetRecordAsync<BridgeFinanceDetailsDto>(
            BridgeQuery.FromHuman().Base(FinanceConstants.Club).WithHumanAndTeam().Props(FinanceConstants.DetailProperties), cancellationToken);
    }

    private Task<BridgeListDto<BridgeClausePlayerDto>> ClausesAsync(CancellationToken cancellationToken)
    {
        return bridge.GetListAsync<BridgeClausePlayerDto>(
            BridgeQuery.FromHuman().List(FinanceConstants.ClausePlayers).WithHumanAndTeam().Props(FinanceConstants.ClauseProperties),
            cancellationToken);
    }
}
