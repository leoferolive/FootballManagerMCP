namespace FootballManager.Infrastructure.Dtos.Finances;

/// <summary>A row of the income or expenditure breakdown.</summary>
internal sealed class BridgeFinanceLineDto
{
    /// <summary>In the game's display language, e.g. "Season tickets".</summary>
    public string? Name { get; set; }

    /// <summary>As written in the screens' currency, e.g. "15,19K €".</summary>
    public string? DisplayValue { get; set; }

    /// <summary>The raw number (pounds).</summary>
    public decimal? PropertyValue { get; set; }

    public decimal? Percentage { get; set; }
    public decimal? MonthToMonthPercentage { get; set; }
}
