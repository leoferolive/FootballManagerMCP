using FootballManager.Domain.Common;

namespace FootballManager.Domain.Finances;

/// <summary>A loan the club repays, as the debts screen shows it. Texts are the game's, in the screens' currency.</summary>
public class ClubLoan
{
    /// <summary>As the game names it, e.g. "Bank loan".</summary>
    public required string Title { get; set; }

    /// <summary>The amount borrowed: the raw number (see <see cref="MoneyValue.RawUnit"/>) with the game's text for what was borrowed.</summary>
    public MoneyValue? Borrowed { get; set; }

    /// <summary>What is left to repay: the game's text only.</summary>
    public MoneyValue? Remaining { get; set; }

    public MoneyValue? MonthlyRepayment { get; set; }
    public string? Interest { get; set; }

    /// <summary>yyyy-MM-dd.</summary>
    public string? StartDate { get; set; }

    /// <summary>yyyy-MM-dd: when the last repayment is due.</summary>
    public string? EndDate { get; set; }
}
