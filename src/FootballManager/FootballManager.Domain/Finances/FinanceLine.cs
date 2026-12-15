using FootballManager.Domain.Common;

namespace FootballManager.Domain.Finances;

/// <summary>One line of the income or expenditure breakdown, e.g. "Season tickets" or "Player wages".</summary>
public class FinanceLine
{
    /// <summary>As the game names it, in its display language.</summary>
    public required string Name { get; set; }

    /// <summary>The raw number (see <see cref="MoneyValue.RawUnit"/>) with the game's text in the screens' currency, e.g. "15,19K €".</summary>
    public MoneyValue? Amount { get; set; }

    /// <summary>Its share of the total, in percent.</summary>
    public decimal? Percentage { get; set; }

    /// <summary>The game's change on the previous month, in percent.</summary>
    public decimal? MonthOnMonthChange { get; set; }
}
