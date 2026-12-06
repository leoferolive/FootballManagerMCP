using FootballManager.Domain.Common;
using FootballManager.Domain.Finances;

namespace FootballManager.Infrastructure.Mappings;

internal static class FinanceMoney
{
    /// <summary>The value with the game's text, or null when the game gave neither (never a zero it didn't send).</summary>
    public static MoneyValue? Of(decimal? amount, string? display = null)
    {
        var text = string.IsNullOrWhiteSpace(display) ? null : display.Trim();
        return amount is null && text is null ? null : new MoneyValue { Amount = amount, Display = text };
    }
}
