namespace FootballManager.Domain.Players;

/// <summary>
/// A player's contract with his club and what he'd cost, as the game shows the user. Text values are in the game's
/// display language.
/// </summary>
public class PlayerContract
{
    /// <summary>The kind of contract, e.g. "Amateur contract", "Part-time contract".</summary>
    public string? Status { get; set; }

    /// <summary>Its term, e.g. "Monthly" (rolling, as amateurs have) or a fixed-term contract.</summary>
    public string? Type { get; set; }

    /// <summary>yyyy-MM-dd; null when the contract has no end date (amateur and non-contract terms).</summary>
    public string? EndDate { get; set; }

    /// <summary>His wage as the game writes it, with its period (e.g. "280 € p/m"); null when it doesn't apply.</summary>
    public string? Wage { get; set; }

    /// <summary>
    /// His weekly wage as the game keeps it internally, a plain number (the game's money unit looks like pounds
    /// sterling per week, whatever currency its screens show; not confirmed). It is NOT in the user's currency: for
    /// that read <see cref="Wage"/>. Null when the wage doesn't apply or the game hasn't sent it.
    /// </summary>
    public long? WageRaw { get; set; }

    /// <summary>The game's estimate of his value, e.g. "0 €" or "40K € - 55K €".</summary>
    public string? Value { get; set; }

    /// <summary>His club's asking price, when it has set one.</summary>
    public long? AskingPrice { get; set; }

    /// <summary>Whether the user can offer him a new contract (a renewal); null when it wasn't read.</summary>
    public bool? CanBeOfferedContract { get; set; }

    /// <summary>How many transfer offers other clubs have on him now; null when it wasn't read.</summary>
    public int? ActiveTransferOffersCount { get; set; }

    /// <summary>E.g. "Not set", "Listed for transfer".</summary>
    public string? TransferStatus { get; set; }
}
