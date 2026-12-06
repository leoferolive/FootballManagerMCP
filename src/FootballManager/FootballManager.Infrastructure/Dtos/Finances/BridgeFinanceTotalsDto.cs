using System.Text.Json.Serialization;
using FootballManager.Infrastructure.Constants;

namespace FootballManager.Infrastructure.Dtos.Finances;

/// <summary>The finance screen's totals, which the game left pending without contexts: any of them can still be missing.</summary>
internal sealed class BridgeFinanceTotalsDto
{
    [JsonPropertyName(FinanceConstants.TotalTransferBudget)]
    public decimal? TotalTransferBudget { get; set; }

    [JsonPropertyName(FinanceConstants.RemainingTransferBudget)]
    public decimal? RemainingTransferBudget { get; set; }

    [JsonPropertyName(FinanceConstants.TotalWageBudget)]
    public decimal? TotalWageBudget { get; set; }
}
