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

    // RemainingTransferBudget and TotalWageBudget map to Club.TransferBudget and Club.WageBudget (not to the FinanceTotals* paths).
    // The current transfer budget: what is left to spend (matches the game's remaining-budget history; checked live once, value 0) and the wage budget's total (WageBudget 49972 - current spending 50272 = RemainingWageBudget
    // -300, the display "R$-8m p/m"). The finance screen's FinanceTotals* paths stay pending even with contexts (issue #19).
    public const string RemainingTransferBudget = "Club.TransferBudget";
    public const string TotalWageBudget = "Club.WageBudget";
}
