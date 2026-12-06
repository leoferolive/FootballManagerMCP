namespace FootballManager.Infrastructure.Constants;

// The club's finances, read from the user's manager (the club is its Club) with the user's manager and team as contexts.
// The numbers the game keeps are raw; their unit is unconfirmed (hypothesis: pounds, wages per week). Only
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

    // Came back pending when read without contexts (issue #19); asked again with them, in a read of their own so that a
    // slow answer never holds the verified values up. Whatever is still unanswered stays null.
    public const string TotalTransferBudget = "Club.FinanceTotalsTransferBudget";
    public const string RemainingTransferBudget = "Club.FinanceTotalsTransferBudgetRemaining";
    public const string TotalWageBudget = "Club.FinanceTotalsWageBudget";
}
