using FootballManager.Api.Responses.Common;

namespace FootballManager.Api.Responses.Finances;

/// <summary>A line of the income or expenditure breakdown.</summary>
public class FinanceLineResponse
{
    public required string Name { get; set; }

    /// <summary>amount is the raw number (see rawUnit), display the game's text in the user's currency (quote it).</summary>
    public MoneyResponse? Amount { get; set; }

    public decimal? Percentage { get; set; }

    /// <summary>The game's change on the previous month, in percent.</summary>
    public decimal? MonthOnMonthChange { get; set; }
}
