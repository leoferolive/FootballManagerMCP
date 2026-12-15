using FootballManager.Domain.Common;

namespace FootballManager.Domain.Finances;

/// <summary>The game's projection for the end of one season, as its finance screen draws it. Amounts are raw numbers (see <see cref="MoneyValue.RawUnit"/>).</summary>
public class FinanceProjection
{
    /// <summary>E.g. "2030/31".</summary>
    public required string Season { get; set; }

    public MoneyValue? Balance { get; set; }
    public MoneyValue? ProfitLoss { get; set; }
    public MoneyValue? Turnover { get; set; }
    public MoneyValue? TransferBudget { get; set; }
}
