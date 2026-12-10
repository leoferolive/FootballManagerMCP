namespace FootballManager.Domain.Common;

/// <summary>
/// The shared money convention: a sum of money as the game gives it: the raw number its code keeps, and, where the game has one, the text its
/// screen shows (in the user's currency and period). The raw number is in pounds sterling (see
/// <see cref="RawUnit"/>), not the user's currency: prefer <see cref="Display"/>.
/// </summary>
public class MoneyValue
{
    /// <summary>
    /// What the raw numbers are. The wages were verified live against the game's own display (38 raw/display pairs in a R$ save), and so
    /// were the fees of the season history (get_player_history: 17695 raw = "110m R$" (m = mil), 5330 raw = "33m R$", about 6.2 R$ per pound,
    /// the same rate as the wages); asking price, balance and budgets are assumed to be in the same unit (pounds), not verified.
    /// </summary>
    public const string RawUnit =
        "Raw amounts are pounds sterling (GBP): wages per week; transfer fees in a player's history were checked too (in a save in R$, display = raw x about 6.2, "
        + "the exchange rate); asking price, balance and budgets are assumed to be in pounds as well (not verified). In a save in R$ the wage display "
        + "is about 27 times the raw wage (the exchange rate times the 4.33 weeks per month the game shows), so the factor depends on the save's currency. "
        + "Quote display (the user's currency and period); convert the raw amount only with care, and don't compare it with figures of another unit.";

    public decimal? Amount { get; set; }

    /// <summary>The game's own text for the value (e.g. "18m R$ p/m"), when the game has one for it.</summary>
    public string? Display { get; set; }
}
