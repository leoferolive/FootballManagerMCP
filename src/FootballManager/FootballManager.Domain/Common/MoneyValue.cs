namespace FootballManager.Domain.Common;

/// <summary>
/// The shared money convention: a sum of money as the game gives it: the raw number its code keeps, and, where the game has one, the text its
/// screen shows (in the user's currency and period). The raw number is in pounds sterling (see
/// <see cref="RawUnit"/>), not the user's currency: prefer <see cref="Display"/>.
/// </summary>
public class MoneyValue
{
    /// <summary>
    /// What the raw numbers are. Only the wages were verified live against the game's own display (38 raw/display pairs in a R$ save);
    /// fees, asking price, balance and budgets are assumed to be in the same unit (pounds), not verified.
    /// </summary>
    public const string RawUnit =
        "Raw amounts are pounds sterling (GBP): wages per week; fees, asking price, balance and budgets are assumed to be in pounds too "
        + "(not verified). Only the wages were verified live against the game's display: in a save in R$ the display is about 27 times "
        + "the raw wage (the exchange rate to R$ times the 4.33 weeks per month the game shows), so the factor depends on the save's currency. "
        + "Quote display (the user's currency and period); convert the raw amount only with care, and don't compare it with figures of another unit.";

    public decimal? Amount { get; set; }

    /// <summary>The game's own text for the value (e.g. "18m R$ p/m"), when the game has one for it.</summary>
    public string? Display { get; set; }
}
