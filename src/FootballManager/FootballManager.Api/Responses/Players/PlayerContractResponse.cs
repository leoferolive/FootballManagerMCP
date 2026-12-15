using FootballManager.Api.Responses.Common;

namespace FootballManager.Api.Responses.Players;

public class PlayerContractResponse
{
    /// <summary>The kind of contract (amateur, part-time, full-time), in the game's language.</summary>
    public string? Status { get; set; }

    /// <summary>Its term: monthly (rolling) or a fixed-term contract.</summary>
    public string? Type { get; set; }

    /// <summary>yyyy-MM-dd; only in get_squad; left out when the game gives none.</summary>
    public string? StartDate { get; set; }

    /// <summary>yyyy-MM-dd; left out when the contract has no end date.</summary>
    public string? EndDate { get; set; }

    /// <summary>
    /// What the user's club pays him (for a loaned-in player only its share): display is the game's text in the user's
    /// currency and period (quote this); amount is the raw number, in pounds sterling per week (see rawUnit), not the
    /// user's currency. Left out when it doesn't apply, the game says "N/D" or hasn't sent it (unknown, not zero).
    /// </summary>
    public MoneyResponse? Wage { get; set; }

    /// <summary>
    /// The whole contract's wage, same shape and unit as wage (differs from wage for loanees and some shared contracts).
    /// </summary>
    public MoneyResponse? FullWage { get; set; }

    /// <summary>The game's estimate of his value.</summary>
    public string? Value { get; set; }

    /// <summary>His club's asking price, when it has set one: only amount, the raw number (pounds sterling, inferred, not verified; not the user's currency).</summary>
    public MoneyResponse? AskingPrice { get; set; }

    /// <summary>Only in get_squad: whether a new contract can be offered (a renewal).</summary>
    public bool? CanBeOfferedContract { get; set; }

    /// <summary>Only in get_squad: how many transfer offers other clubs have on him now.</summary>
    public int? ActiveTransferOffersCount { get; set; }

    public string? TransferStatus { get; set; }

    /// <summary>Appearance, goal, clean sheet, loyalty, ... bonuses as the contract screen lists them (the game's text); only in get_squad; left out when there are none.</summary>
    public List<Transfers.ContractAddOnResponse>? Bonuses { get; set; }

    /// <summary>Release clauses (each kind), wage rises, sell-on, ... as the contract screen lists them (the game's text); only in get_squad; left out when there are none.</summary>
    public List<Transfers.ContractAddOnResponse>? Clauses { get; set; }
}
