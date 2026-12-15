using System.Text.Json.Serialization;
using FootballManager.Infrastructure.Constants;

namespace FootballManager.Infrastructure.Dtos.Finances;

/// <summary>The club's finance screens beyond the budgets (includeDetails), keyed by the game's property paths. Amounts in pounds, wages per week.</summary>
internal sealed class BridgeFinanceDetailsDto
{
    [JsonPropertyName(FinanceConstants.CanViewReport)]
    public bool? CanViewReport { get; set; }

    [JsonPropertyName(FinanceConstants.CanViewIncome)]
    public bool? CanViewIncome { get; set; }

    [JsonPropertyName(FinanceConstants.CanViewExpenditure)]
    public bool? CanViewExpenditure { get; set; }

    [JsonPropertyName(FinanceConstants.CanViewWages)]
    public bool? CanViewWages { get; set; }

    [JsonPropertyName(FinanceConstants.CanViewDebts)]
    public bool? CanViewDebts { get; set; }

    [JsonPropertyName(FinanceConstants.CanViewProjections)]
    public bool? CanViewProjections { get; set; }

    [JsonPropertyName(FinanceConstants.CanViewClauses)]
    public bool? CanViewClauses { get; set; }

    [JsonPropertyName(FinanceConstants.TransferSpending)]
    public decimal? TransferSpending { get; set; }

    [JsonPropertyName(FinanceConstants.WagesScreen)]
    public BridgeWagesScreenDto? WagesScreen { get; set; }

    [JsonPropertyName(FinanceConstants.IncomeThisSeason)]
    public decimal? IncomeThisSeason { get; set; }

    [JsonPropertyName(FinanceConstants.ExpenditureThisSeason)]
    public decimal? ExpenditureThisSeason { get; set; }

    [JsonPropertyName(FinanceConstants.IncomeLines)]
    public List<BridgeFinanceLineDto>? IncomeLines { get; set; }

    [JsonPropertyName(FinanceConstants.ExpenditureLines)]
    public List<BridgeFinanceLineDto>? ExpenditureLines { get; set; }

    [JsonPropertyName(FinanceConstants.IncomeLastSeason)]
    public decimal? IncomeLastSeason { get; set; }

    [JsonPropertyName(FinanceConstants.ExpenditureLastSeason)]
    public decimal? ExpenditureLastSeason { get; set; }

    [JsonPropertyName(FinanceConstants.TotalDebt)]
    public decimal? TotalDebt { get; set; }

    [JsonPropertyName(FinanceConstants.NetDebt)]
    public decimal? NetDebt { get; set; }

    [JsonPropertyName(FinanceConstants.TransferDebt)]
    public decimal? TransferDebt { get; set; }

    [JsonPropertyName(FinanceConstants.Loans)]
    public List<BridgeLoanDto>? Loans { get; set; }

    [JsonPropertyName(FinanceConstants.BalanceProjection)]
    public BridgeProjectionDto? BalanceProjection { get; set; }

    [JsonPropertyName(FinanceConstants.ProfitLossProjection)]
    public BridgeProjectionDto? ProfitLossProjection { get; set; }

    [JsonPropertyName(FinanceConstants.TurnoverProjection)]
    public BridgeProjectionDto? TurnoverProjection { get; set; }

    [JsonPropertyName(FinanceConstants.TransferBudgetProjection)]
    public BridgeProjectionDto? TransferBudgetProjection { get; set; }
}
