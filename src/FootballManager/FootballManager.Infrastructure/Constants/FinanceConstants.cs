namespace FootballManager.Infrastructure.Constants;

// The club's finances, read from the user's manager (the club is its Club) with the user's manager and team as contexts.
// The numbers the game keeps are raw; their unit is pounds sterling (wages per week), verified live against the display. Only
// RemainingWageBudgetWithText is the game's own text, in the user's currency and period.
internal static class FinanceConstants
{
    // Verified readable (FM27 27.1.1).
    public const string RemainingWageBudget = "Club.RemainingWageBudget";
    public const string RemainingWageBudgetText = "Club.RemainingWageBudgetWithText";
    public const string OriginalTransferBudget = "Club.OriginalTransferBudget";
    public const string OverallBalance = "Club.OverallBalance";
    public const string CurrentWageSpending = "Club.CurrentWageSpending";
    public const string CommittedWageSpending = "Club.CommittedWageSpending";
    public const string PurchasedTransferBudget = "Club.HumanPurchasedTransferBudget";
    public const string PurchasedWageBudget = "Club.HumanPurchasedWageBudget";
    public const string LastYearFeesPaid = "Club.LastYearTransferStatsFeesPaid";
    public const string CanViewBudgets = "Club.CanViewRecruitmentBudgets";

    // Came back pending when read without contexts (issue #19); asked with them in the same read. Not confirmed readable:
    // whatever the game leaves unanswered is left out of the answer.
    public const string TotalTransferBudget = "Club.FinanceTotalsTransferBudget";
    public const string RemainingTransferBudget = "Club.FinanceTotalsTransferBudgetRemaining";
    public const string TotalWageBudget = "Club.FinanceTotalsWageBudget";
}
