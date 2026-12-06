using System.Text.Json.Serialization;
using FootballManager.Infrastructure.Constants;

namespace FootballManager.Infrastructure.Dtos.Finances;

/// <summary>The club's finances (raw numbers, unit unconfirmed), read from the user's manager.</summary>
internal sealed class BridgeClubFinancesDto
{
    [JsonPropertyName(FinanceConstants.RemainingWageBudget)]
    public decimal? RemainingWageBudget { get; set; }

    [JsonPropertyName(FinanceConstants.RemainingWageBudgetText)]
    public string? RemainingWageBudgetText { get; set; }

    [JsonPropertyName(FinanceConstants.OriginalTransferBudget)]
    public decimal? OriginalTransferBudget { get; set; }

    [JsonPropertyName(FinanceConstants.OverallBalance)]
    public decimal? OverallBalance { get; set; }

    [JsonPropertyName(FinanceConstants.CurrentWageSpending)]
    public decimal? CurrentWageSpending { get; set; }

    [JsonPropertyName(FinanceConstants.CommittedWageSpending)]
    public decimal? CommittedWageSpending { get; set; }

    [JsonPropertyName(FinanceConstants.PurchasedTransferBudget)]
    public decimal? PurchasedTransferBudget { get; set; }

    [JsonPropertyName(FinanceConstants.PurchasedWageBudget)]
    public decimal? PurchasedWageBudget { get; set; }

    [JsonPropertyName(FinanceConstants.LastYearFeesPaid)]
    public decimal? LastYearFeesPaid { get; set; }

    [JsonPropertyName(FinanceConstants.CanViewBudgets)]
    public bool? CanViewBudgets { get; set; }

    // The finance screen's totals: pending without contexts in issue #19, not confirmed readable.
    [JsonPropertyName(FinanceConstants.TotalTransferBudget)]
    public decimal? TotalTransferBudget { get; set; }

    [JsonPropertyName(FinanceConstants.RemainingTransferBudget)]
    public decimal? RemainingTransferBudget { get; set; }

    [JsonPropertyName(FinanceConstants.TotalWageBudget)]
    public decimal? TotalWageBudget { get; set; }
}
