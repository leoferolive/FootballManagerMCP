using FootballManager.Domain.Common;
using FootballManager.Domain.Finances;
using FootballManager.Infrastructure.Dtos;
using FootballManager.Infrastructure.Dtos.Scouting;

namespace FootballManager.Infrastructure.Mappings;

internal static class Money
{
    /// <summary>A wage the game keeps as a number and writes as text; 0 and "N/A" or "N/D" mean it doesn't apply (absent, not zero).</summary>
    public static MoneyValue? Wage(BridgeOptionDto? wage)
    {
        return wage is { PropertyValue: > 0 } ? Of(wage.PropertyValue, wage.DisplayValue) : null;
    }

    /// <summary>The whole contract's wage: the sort value is the raw number; 0 or none means it doesn't apply.</summary>
    public static MoneyValue? FullWage(BridgeSortedValueDto? wage)
    {
        return wage is { SortValue: > 0 } ? Of((decimal)wage.SortValue, wage.DisplayValue) : null;
    }

    /// <summary>A price the club may not have set (the game sends -1): the raw number only.</summary>
    public static MoneyValue? Price(long? price)
    {
        return price > 0 ? Of(price) : null;
    }

    /// <summary>The value with the game's text, or null when the game gave neither (never a zero it didn't send).</summary>
    public static MoneyValue? Of(decimal? amount, string? display = null)
    {
        var text = string.IsNullOrWhiteSpace(display) ? null : display.Trim();
        return amount is null && text is null ? null : new MoneyValue { Amount = amount, Display = text };
    }
}
