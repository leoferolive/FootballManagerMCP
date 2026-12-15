using FootballManager.Api.Responses.Common;

namespace FootballManager.Api.Responses.Finances;

/// <summary>A season's income and spending.</summary>
public class FinancePeriodResponse
{
    public MoneyResponse? Income { get; set; }
    public MoneyResponse? Expenditure { get; set; }

    /// <summary>Income minus expenditure (amount only).</summary>
    public MoneyResponse? ProfitLoss { get; set; }

    /// <summary>Largest first; left out when there are none.</summary>
    public List<FinanceLineResponse>? IncomeLines { get; set; }

    public List<FinanceLineResponse>? ExpenditureLines { get; set; }
}
