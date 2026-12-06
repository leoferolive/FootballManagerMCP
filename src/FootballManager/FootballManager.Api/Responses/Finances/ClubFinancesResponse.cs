using FootballManager.Api.Responses.Common;

namespace FootballManager.Api.Responses.Finances;

/// <summary>
/// The user's club's finances. A value the game didn't answer, or that the board hides, is left out of the JSON;
/// the rest are <see cref="MoneyResponse"/>.
/// </summary>
public class ClubFinancesResponse
{
    /// <summary>What the raw amounts are: pounds sterling, wages per week (verified live against the display). Read it before using one.</summary>
    public required string RawUnit { get; set; }

    /// <summary>Whether the board lets the user see the budgets; false leaves transferBudget and wageBudget as {} apart from the wage spending (to be confirmed live). Left out when the game didn't answer, and then budgets are treated as visible.</summary>
    public bool? CanViewBudgets { get; set; }

    public TransferBudgetResponse TransferBudget { get; set; } = new();
    public WageBudgetResponse WageBudget { get; set; } = new();
    public MoneyResponse? Balance { get; set; }
    public MoneyResponse? LastYearTransferFeesPaid { get; set; }

    /// <summary>What is missing or uncertain, to pass on to the user.</summary>
    public List<string> Warnings { get; set; } = [];
}

public class TransferBudgetResponse
{
    /// <summary>The budget the season started with.</summary>
    public MoneyResponse? Initial { get; set; }

    /// <summary>Extra transfer budget the user bought from the wage budget.</summary>
    public MoneyResponse? Purchased { get; set; }

    public MoneyResponse? Total { get; set; }

    /// <summary>What is left to spend on transfers. Null when the game didn't answer: never work it out from Initial.</summary>
    public MoneyResponse? Remaining { get; set; }
}

public class WageBudgetResponse
{
    public MoneyResponse? Total { get; set; }
    public MoneyResponse? Remaining { get; set; }
    public MoneyResponse? Purchased { get; set; }

    /// <summary>What the club's wages cost now.</summary>
    public MoneyResponse? CurrentSpending { get; set; }

    /// <summary>What they cost counting the contracts already agreed.</summary>
    public MoneyResponse? CommittedSpending { get; set; }
}
