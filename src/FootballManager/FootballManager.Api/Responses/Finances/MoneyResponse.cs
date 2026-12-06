namespace FootballManager.Api.Responses.Finances;

/// <summary>
/// A sum from the game: <c>amount</c>, the raw number the game keeps (unit UNCONFIRMED: see ClubFinancesResponse.RawUnit,
/// never present it as the user's currency), and <c>display</c>, the game's own text in the user's currency and period,
/// when the game has one for the value.
/// </summary>
public class MoneyResponse
{
    public decimal? Amount { get; set; }
    public string? Display { get; set; }
}
