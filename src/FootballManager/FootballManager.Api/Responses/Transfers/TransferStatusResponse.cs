using FootballManager.Api.Responses.Common;

namespace FootballManager.Api.Responses.Transfers;

/// <summary>
/// The user's club's negotiations and the squad's transfer situation, read live. Text is in the game's display language.
/// </summary>
public class TransferStatusResponse
{
    /// <summary>What the raw amounts are (pounds sterling; checked live for wages and offer fees; a loan's fee is per week). Read it before using one.</summary>
    public required string RawUnit { get; set; }

    /// <summary>The game's date, yyyy-MM-dd; left out when it wasn't read.</summary>
    public string? GameDate { get; set; }

    /// <summary>The months window expiringContracts used.</summary>
    public int ExpiringWithinMonths { get; set; }

    /// <summary>Formal offers other clubs have made for the user's players.</summary>
    public List<TransferOfferResponse> IncomingOffers { get; set; } = [];

    /// <summary>Clubs interested in the user's players without a formal offer.</summary>
    public List<TransferInterestResponse> Interests { get; set; } = [];

    /// <summary>Players the club has listed for transfer or loan.</summary>
    public List<ListedPlayerResponse> Listed { get; set; } = [];

    /// <summary>Contracts that end within expiringWithinMonths, soonest first.</summary>
    public List<ExpiringContractResponse> ExpiringContracts { get; set; } = [];

    /// <summary>Offers the user made; left out when they couldn't be read (see warnings), an empty list when there are none.</summary>
    public List<TransferOfferResponse>? OutgoingOffers { get; set; }

    /// <summary>What is missing or uncertain, to pass on to the user. Left out when there's nothing.</summary>
    public List<string>? Warnings { get; set; }
}

public class TransferClubResponse
{
    /// <summary>The game's id of the club; left out when the game didn't send it.</summary>
    public int? Id { get; set; }

    public string? Name { get; set; }
}

/// <summary>A formal proposal on a player.</summary>
public class TransferOfferResponse
{
    /// <summary>The game's id of the offer (from the transfer activity screen); left out when only the player's list had it.</summary>
    public int? OfferId { get; set; }

    /// <summary>The FM id of the player the offer is about.</summary>
    public int? PlayerId { get; set; }

    public string? PlayerName { get; set; }

    /// <summary>The other club: the one offering for one of the user's players, or the one the user offered to.</summary>
    public TransferClubResponse? Club { get; set; }

    /// <summary>
    /// yyyy-MM-dd, only from the player's offer list: the day a transfer or loan offer was made (seen live in 27.2.0), and for a
    /// contract-end approach the day the contract ends.
    /// </summary>
    public string? Date { get; set; }

    /// <summary>The offer's type in the game's language (Portuguese: "Transferência", "Fim De Contrato").</summary>
    public string? Type { get; set; }

    /// <summary>The game's number for the type (1 seen live for a transfer); only the activity screen sends it.</summary>
    public int? TypeId { get; set; }

    /// <summary>
    /// The total transfer cost: display is the game's text (quote it); amount the game's number when it sends one, in pounds (not the
    /// user's currency: see rawUnit). For a loan the amount is the fee per week, while display is per month.
    /// </summary>
    public MoneyResponse? Fee { get; set; }

    /// <summary>The wage offered: the game's text only.</summary>
    public MoneyResponse? Wage { get; set; }

    /// <summary>The negotiation stage in the game's language (Portuguese "Contrato"). Only from the activity screen.</summary>
    public string? Status { get; set; }

    /// <summary>The game's number for the stage (8 seen live for "Contract").</summary>
    public int? StatusId { get; set; }

    /// <summary>Whether the offer waits for the user's answer. Only from the activity screen.</summary>
    public bool? RequiresResponse { get; set; }

    /// <summary>Whether the game lets the user reject, cancel or withdraw it now. Only from the activity screen.</summary>
    public bool? CanRejectCancelWithdraw { get; set; }

    /// <summary>
    /// Whether the game lets the user accept it now. Only from the activity screen. Seen live only as false, on offers already
    /// accepted (stage 8, talks with the player); its value on an offer awaiting the user's answer is not verified.
    /// </summary>
    public bool? CanAccept { get; set; }

    /// <summary>Whether the game lets the user stall it now. Only from the activity screen.</summary>
    public bool? CanStall { get; set; }

    /// <summary>The terms the activity screen's table shows, in the game's words; left out when it shows none.</summary>
    public TransferOfferTermsResponse? Terms { get; set; }

    /// <summary>
    /// "squadList" (the player's offer list) or "transferActivity" (the club's transfer activity screen). A squadList offer the
    /// activity screen also has comes with the screen's offerId, numbers, stage, answers and terms.
    /// </summary>
    public required string Source { get; set; }
}

/// <summary>
/// An offer's terms as the transfer activity screen's table writes them (the game's language). For a loan the clauses hold its
/// duration and the squad role promised, the options what was agreed (e.g. that it can't be cancelled, cup games), the fee
/// note the share of the wage paid.
/// </summary>
public class TransferOfferTermsResponse
{
    public string? FeeNote { get; set; }
    public List<string> Clauses { get; set; } = [];
    public List<string> Options { get; set; } = [];
    public string? Duration { get; set; }

    /// <summary>The game's count line, e.g. "1 cláusula, 2 opções".</summary>
    public string? Summary { get; set; }

    /// <summary>How many clauses the table doesn't show; left out when none.</summary>
    public int? MoreClauses { get; set; }
}

/// <summary>A bonus or clause of a contract, as the contract screen lists it (the game's text).</summary>
public class ContractAddOnResponse
{
    public required string Name { get; set; }

    /// <summary>The amount as the game writes it, in the user's currency.</summary>
    public string? Value { get; set; }

    /// <summary>The game's detail line (e.g. the condition of a bonus).</summary>
    public string? Info { get; set; }

    /// <summary>True when the game shows it disabled; left out otherwise.</summary>
    public bool? Disabled { get; set; }
}

public class TransferInterestResponse
{
    public int? PlayerId { get; set; }
    public string? PlayerName { get; set; }
    public TransferClubResponse? Club { get; set; }

    /// <summary>The game's word for it, in the game's language (Portuguese: "Interesse activo", "Falada").</summary>
    public string? Kind { get; set; }
}

public class TransferStatusInfoResponse
{
    /// <summary>The game's number: 0 seen live with "Listed", 2 with "Undefined" (not set); others unverified.</summary>
    public int? Category { get; set; }

    public string? Text { get; set; }

    /// <summary>The game's note under the status, e.g. why the club wants to list him.</summary>
    public string? Hint { get; set; }
}

public class ListedPlayerResponse
{
    public int PlayerId { get; set; }
    public required string Name { get; set; }
    public bool ListedForTransfer { get; set; }
    public bool ListedForLoan { get; set; }
    public TransferStatusInfoResponse? TransferStatus { get; set; }
    public TransferStatusInfoResponse? LoanStatus { get; set; }
}

public class ExpiringContractResponse
{
    public int PlayerId { get; set; }
    public required string Name { get; set; }

    /// <summary>yyyy-MM-dd.</summary>
    public required string EndDate { get; set; }

    /// <summary>Whole months from the game's date to the end date (0 when it ends within the month).</summary>
    public int MonthsLeft { get; set; }

    /// <summary>Whether the user can offer him a new contract now (a renewal).</summary>
    public bool? CanBeOfferedContract { get; set; }

    public int? ActiveTransferOffersCount { get; set; }

    /// <summary>The contract's wage: display is the game's text (quote it), amount the raw number (see rawUnit).</summary>
    public MoneyResponse? Wage { get; set; }

    /// <summary>The squad role agreed in the contract, in the game's words.</summary>
    public string? SquadStatus { get; set; }

    /// <summary>The staff's advice on renewing, in the game's words (e.g. "Propor Contrato", "Adiar decisão", "Não oferecer contrato").</summary>
    public string? RenewalAdvice { get; set; }

    /// <summary>The contract's bonuses; left out when the game didn't send them.</summary>
    public List<ContractAddOnResponse>? Bonuses { get; set; }

    /// <summary>The contract's clauses (release clauses among them); left out when the game didn't send them.</summary>
    public List<ContractAddOnResponse>? Clauses { get; set; }
}
