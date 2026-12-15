using FootballManager.Domain.Common;

namespace FootballManager.Domain.Finances;

/// <summary>A season's income and spending, with the lines the finance screen breaks them into (this season only).</summary>
public class FinancePeriod
{
    public MoneyValue? Income { get; set; }
    public MoneyValue? Expenditure { get; set; }

    /// <summary>Income minus expenditure (raw amount only); null when either is missing.</summary>
    public MoneyValue? ProfitLoss { get; set; }

    /// <summary>The lines with money in them, largest first.</summary>
    public List<FinanceLine> IncomeLines { get; set; } = [];

    public List<FinanceLine> ExpenditureLines { get; set; } = [];
}
