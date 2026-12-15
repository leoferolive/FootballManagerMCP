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

    // What includeDetails adds (port of upstream f40520b; these paths were read live by the upstream's author, not yet in this fork's 27.2.0
    // saves, and may be the way past the pending FinanceTotals* paths of issue #19). They are read on the club itself (base "Club",
    // so no "Club." prefix), with the user's manager and team as contexts. Amounts in pounds, wages per week; the lists and the wages
    // screen carry the game's own text in the screens' currency. The first read of a session often comes back pending: a second answers.
    public const string Club = "Club";

    // What the game lets the user's manager see, one flag per finance screen (a flag the game doesn't answer hides nothing).
    public const string CanViewReport = "CanViewFinancesReport";
    public const string CanViewIncome = "CanViewFinancesIncome";
    public const string CanViewExpenditure = "CanViewFinancesExpenditure";
    public const string CanViewWages = "CanViewFinancesWages";
    public const string CanViewDebts = "CanViewFinancesDebtLoans";
    public const string CanViewProjections = "CanViewFinancesProjections";
    public const string CanViewClauses = "CanViewTransferClauses";

    public const string TransferSpending = "TransferExpenditureThisSeason";

    // The wages screen: the figures as the game writes them, and the wages per squad status with the most it advises paying.
    public const string WagesScreen = "WagesData";

    public const string IncomeThisSeason = "TotalIncomeThisSeason";
    public const string ExpenditureThisSeason = "TotalExpenditureThisSeason";
    public const string IncomeLines = "IncomeBreakdownThisSeason";
    public const string ExpenditureLines = "ExpenditureBreakdownThisSeason";
    public const string IncomeLastSeason = "TotalIncomeLastSeason";
    public const string ExpenditureLastSeason = "TotalExpenditureLastSeason";

    // The debts screen lists each loan, then a summary row of them all without dates.
    public const string TotalDebt = "TotalDebt";
    public const string NetDebt = "NetDebt";
    public const string TransferDebt = "TransferDebt";
    public const string Loans = "DebtsAndLoansData";

    // Each for the end of this season and the next two (ProjectionEndOfSeasonOne to Three).
    public const string BalanceProjection = "ProjectionBalance";
    public const string ProfitLossProjection = "ProjectionProfitLoss";
    public const string TurnoverProjection = "ProjectionTurnover";
    public const string TransferBudgetProjection = "ProjectionTransferBudget";

    // The transfer clauses screen: a row per player with clauses, each holding his clauses. Instalments are the clauses with
    // payments left (the game's type ids have no name the plugin can find).
    public const string ClausePlayers = Club + ".TransferClauses.TransferClausesAll";
    public const string ClausePlayerId = "Person." + GameConstants.UniqueId;
    public const string ClausePlayerName = "Person." + GameConstants.Name;
    public const string PlayerClauses = "TransferPersonClauses";

    public static readonly string[] ClauseProperties = [ClausePlayerId, ClausePlayerName, PlayerClauses];

    public static readonly string[] DetailProperties =
    [
        CanViewReport, CanViewIncome, CanViewExpenditure, CanViewWages, CanViewDebts, CanViewProjections, CanViewClauses,
        TransferSpending, WagesScreen,
        IncomeThisSeason, ExpenditureThisSeason, IncomeLines, ExpenditureLines, IncomeLastSeason, ExpenditureLastSeason,
        TotalDebt, NetDebt, TransferDebt, Loans,
        BalanceProjection, ProfitLossProjection, TurnoverProjection, TransferBudgetProjection
    ];
}
