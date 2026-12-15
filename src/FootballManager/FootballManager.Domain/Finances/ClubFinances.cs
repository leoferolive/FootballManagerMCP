using FootballManager.Domain.Common;

namespace FootballManager.Domain.Finances;

/// <summary>
/// The user's club's finances as the game's club record holds them: the transfer and wage budgets, what the wages
/// cost and the balance. Every value can be null: the game leaves out what it doesn't answer in this context.
/// </summary>
public class ClubFinances
{
    /// <summary>What the raw numbers are (pounds, assumed: only wages were verified live); see <see cref="MoneyValue.RawUnit"/>.</summary>
    public const string RawUnit = MoneyValue.RawUnit;

    /// <summary>Whether the board lets the user see the club's budgets (the recruitment budget screen's permission).</summary>
    public bool? CanViewBudgets { get; set; }

    public TransferBudget TransferBudget { get; set; } = new();
    public WageBudget WageBudget { get; set; } = new();

    /// <summary>The club's overall balance.</summary>
    public MoneyValue? Balance { get; set; }

    /// <summary>The transfer fees the club paid last year.</summary>
    public MoneyValue? LastYearTransferFeesPaid { get; set; }

    // The parts below only come with includeDetails (they cost two more reads). A screen the game doesn't let the user's
    // manager see is left null/empty.

    /// <summary>What the club spent on transfers this season.</summary>
    public MoneyValue? TransferSpendingThisSeason { get; set; }

    /// <summary>This season's income and spending with their lines; null when not asked for or the board hides it.</summary>
    public FinancePeriod? ThisSeason { get; set; }

    /// <summary>Last season's income and spending (totals only).</summary>
    public FinancePeriod? LastSeason { get; set; }

    public ClubDebts? Debts { get; set; }

    /// <summary>The other clauses of the club's transfers, due to it or by it: sell-ons, appearance fees, bonuses, ...</summary>
    public List<TransferClause> TransferClauses { get; set; } = [];

    /// <summary>The game's projections for the end of this season and the next two.</summary>
    public List<FinanceProjection> Projections { get; set; } = [];

    /// <summary>The game paths asked of the game that it left unanswered (pending) or rejected: those values stay null.</summary>
    public List<string> Unanswered { get; set; } = [];

    /// <summary>What to tell the user about what is missing or uncertain.</summary>
    public List<string> Warnings { get; set; } = [];
}

public class TransferBudget
{
    /// <summary>The budget the season started with (the game's "original" transfer budget).</summary>
    public MoneyValue? Initial { get; set; }

    /// <summary>Extra transfer budget the user bought from the wage budget (or null when the game didn't say).</summary>
    public MoneyValue? Purchased { get; set; }

    /// <summary>
    /// What is left to spend on transfers (the club's current transfer budget): matches the game's remaining-budget history, checked live once (0). Null when the game doesn't answer, and then
    /// it must not be worked out from <see cref="Initial"/>, which ignores what was already spent and sold.
    /// </summary>
    public MoneyValue? Remaining { get; set; }
}

public class WageBudget
{
    /// <summary>The club's total wage budget (Remaining plus CurrentSpending).</summary>
    public MoneyValue? Total { get; set; }

    /// <summary>The wage budget left; display is the game's text for it.</summary>
    public MoneyValue? Remaining { get; set; }

    /// <summary>Extra wage budget the user bought from the transfer budget.</summary>
    public MoneyValue? Purchased { get; set; }

    /// <summary>What the club's wages cost now.</summary>
    public MoneyValue? CurrentSpending { get; set; }

    /// <summary>What the club's wages cost counting the contracts already agreed.</summary>
    public MoneyValue? CommittedSpending { get; set; }

    // Only with includeDetails (the wages screen).

    /// <summary>The share of the wage budget the wages take, in percent (over 100 when over budget).</summary>
    public double? UsedPercentage { get; set; }

    /// <summary>Next season's wage budget as the game writes it (its text only, e.g. when not yet announced).</summary>
    public MoneyValue? NextSeasonBudget { get; set; }

    /// <summary>The wages per squad status with the most the game advises paying a player of that status.</summary>
    public List<SquadStatusWages> BySquadStatus { get; set; } = [];
}
