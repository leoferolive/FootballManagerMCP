using FootballManager.Api.Responses.Common;

namespace FootballManager.Api.Responses.Players;

public class PlayerContractResponse
{
    /// <summary>The kind of contract (amateur, part-time, full-time), in the game's language.</summary>
    public string? Status { get; set; }

    /// <summary>Its term: monthly (rolling) or a fixed-term contract.</summary>
    public string? Type { get; set; }

    /// <summary>yyyy-MM-dd; left out when the contract has no end date.</summary>
    public string? EndDate { get; set; }

    /// <summary>
    /// His wage: display is the game's text in the user's currency and period (quote this); amount is the raw number,
    /// whose unit is not confirmed (looks like pounds sterling per week): never present it as the user's currency.
    /// Left out when it doesn't apply or the game hasn't sent it.
    /// </summary>
    public MoneyResponse? Wage { get; set; }

    /// <summary>The game's estimate of his value.</summary>
    public string? Value { get; set; }

    /// <summary>His club's asking price, when it has set one: only amount, the raw number (unit unconfirmed, not the user's currency).</summary>
    public MoneyResponse? AskingPrice { get; set; }

    /// <summary>Only in get_squad: whether a new contract can be offered (a renewal).</summary>
    public bool? CanBeOfferedContract { get; set; }

    /// <summary>Only in get_squad: how many transfer offers other clubs have on him now.</summary>
    public int? ActiveTransferOffersCount { get; set; }

    public string? TransferStatus { get; set; }
}
