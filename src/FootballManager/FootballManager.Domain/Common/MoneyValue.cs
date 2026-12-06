namespace FootballManager.Domain.Common;

/// <summary>
/// The shared money convention: a sum of money as the game gives it: the raw number its code keeps, and, where the game has one, the text its
/// screen shows (in the user's currency and period). The raw number's unit is NOT confirmed (see
/// <c>Finances.ClubFinances.RawUnit</c>): never present it as the user's currency; prefer <see cref="Display"/>.
/// </summary>
public class MoneyValue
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

    public decimal? Amount { get; set; }

    /// <summary>The game's own text for the value (e.g. "18m R$ p/m"), when the game has one for it.</summary>
    public string? Display { get; set; }
}
