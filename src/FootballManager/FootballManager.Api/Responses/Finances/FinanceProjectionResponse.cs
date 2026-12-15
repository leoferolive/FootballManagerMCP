using FootballManager.Api.Responses.Common;

namespace FootballManager.Api.Responses.Finances;

/// <summary>The game's projection for the end of one season (amounts raw, see rawUnit).</summary>
public class FinanceProjectionResponse
{
    public required string Season { get; set; }
    public MoneyResponse? Balance { get; set; }
    public MoneyResponse? ProfitLoss { get; set; }
    public MoneyResponse? Turnover { get; set; }
    public MoneyResponse? TransferBudget { get; set; }
}
