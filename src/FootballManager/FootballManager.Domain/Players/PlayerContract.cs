using FootballManager.Domain.Common;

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

    /// <summary>yyyy-MM-dd; only with includeContracts in the user's squad; null when the game gives none.</summary>
    public string? StartDate { get; set; }

    /// <summary>yyyy-MM-dd; null when the contract has no end date (amateur and non-contract terms).</summary>
    public string? EndDate { get; set; }

    /// <summary>
    /// What the user's club pays him: the game's text (in the user's currency, with its period) as display, and the raw
    /// number as amount (see <see cref="MoneyValue.RawUnit"/>). For a loaned-in player only the club's share. Null when
    /// it doesn't apply, the game says "N/D" (0) or it wasn't sent: absent, not zero.
    /// </summary>
    public MoneyValue? Wage { get; set; }

    /// <summary>
    /// The whole contract's wage (not only the club's share), same shape and unit as <see cref="Wage"/>. Null when it
    /// wasn't sent. Live check pending where it is read from a competition's stats screen.
    /// </summary>
    public MoneyValue? FullWage { get; set; }

    /// <summary>The game's estimate of his value, e.g. "0 €" or "40K € - 55K €".</summary>
    public string? Value { get; set; }

    /// <summary>His club's asking price, when it has set one: the raw number only (see <see cref="MoneyValue.RawUnit"/>).</summary>
    public MoneyValue? AskingPrice { get; set; }

    /// <summary>Whether the user can offer him a new contract (a renewal); null when it wasn't read.</summary>
    public bool? CanBeOfferedContract { get; set; }

    /// <summary>How many transfer offers other clubs have on him now; null when it wasn't read.</summary>
    public int? ActiveTransferOffersCount { get; set; }

    /// <summary>E.g. "Not set", "Listed for transfer".</summary>
    public string? TransferStatus { get; set; }

    /// <summary>Appearance, goal, clean sheet, loyalty, ... bonuses as the contract screen lists them; null when the game didn't send the list.</summary>
    public List<Transfers.ContractAddOn>? Bonuses { get; set; }

    /// <summary>Release clauses, wage rises, sell-on, ... as the contract screen lists them; null when the game didn't send the list.</summary>
    public List<Transfers.ContractAddOn>? Clauses { get; set; }
}
