using FootballManager.Domain.Common;

namespace FootballManager.Domain.Finances;

/// <summary>
/// The user's club's finances as the game's club record holds them: the transfer and wage budgets, what the wages
/// cost and the balance. Every value can be null: the game leaves out what it doesn't answer in this context.
/// </summary>
public class ClubFinances
{
    /// <summary>
    /// What the raw numbers are, which has NOT been confirmed in the game. Hypothesis (from the ratio between a raw
    /// wage and the game's own text for it): pounds sterling, wages per week, while the game's text is in the user's
    /// currency and period. Only the text (display) is in the user's currency.
    /// </summary>
    public const string RawUnit =
        "UNCONFIRMED. Hypothesis: raw amounts are pounds sterling (GBP), wage figures per week, while display is the game's "
        + "own text in the user's currency and period (e.g. R$ per month). Never present an amount as the user's currency; "
        + "quote display where there is one, and don't compare amounts with figures of another unit.";

    /// <summary>Whether the board lets the user see the club's budgets (the recruitment budget screen's permission).</summary>
    public bool? CanViewBudgets { get; set; }

    public TransferBudget TransferBudget { get; set; } = new();
    public WageBudget WageBudget { get; set; } = new();

    /// <summary>The club's overall balance.</summary>
    public MoneyValue? Balance { get; set; }

    /// <summary>The transfer fees the club paid last year.</summary>
    public MoneyValue? LastYearTransferFeesPaid { get; set; }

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

    /// <summary>The finance screen's total transfer budget. Not confirmed readable: null when the game leaves it pending.</summary>
    public MoneyValue? Total { get; set; }

    /// <summary>
    /// What is left to spend on transfers. Not confirmed readable: null when the game leaves it pending, and then it must
    /// not be worked out from <see cref="Initial"/>, which ignores what was already spent and sold.
    /// </summary>
    public MoneyValue? Remaining { get; set; }
}

public class WageBudget
{
    /// <summary>The finance screen's total wage budget. Not confirmed readable: null when the game leaves it pending.</summary>
    public MoneyValue? Total { get; set; }

    /// <summary>The wage budget left; display is the game's text for it.</summary>
    public MoneyValue? Remaining { get; set; }

    /// <summary>Extra wage budget the user bought from the transfer budget.</summary>
    public MoneyValue? Purchased { get; set; }

    /// <summary>What the club's wages cost now.</summary>
    public MoneyValue? CurrentSpending { get; set; }

    /// <summary>What the club's wages cost counting the contracts already agreed.</summary>
    public MoneyValue? CommittedSpending { get; set; }
}
