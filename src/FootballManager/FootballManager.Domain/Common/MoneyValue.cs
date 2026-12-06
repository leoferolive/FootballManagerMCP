namespace FootballManager.Domain.Common;

/// <summary>
/// The shared money convention: a sum of money as the game gives it: the raw number its code keeps, and, where the game has one, the text its
/// screen shows (in the user's currency and period). The raw number's unit is NOT confirmed (see
/// <c>Finances.ClubFinances.RawUnit</c>): never present it as the user's currency; prefer <see cref="Display"/>.
/// </summary>
public class MoneyValue
{
    public decimal? Amount { get; set; }

    /// <summary>The game's own text for the value (e.g. "18m R$ p/m"), when the game has one for it.</summary>
    public string? Display { get; set; }
}
