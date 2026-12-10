using FootballManager.Domain.Common;

namespace FootballManager.Domain.Transfers;

/// <summary>
/// A formal transfer proposal on a player, as the game's transfer screens show it. Text values are in the game's display
/// language; the numbers are the game's own and are given next to their text.
/// </summary>
public class TransferOffer
{
    /// <summary>Where the offer was read: the player's offer list in the squad, or the club's transfer activity screen.</summary>
    public const string SquadListSource = "squadList";

    public const string TransferActivitySource = "transferActivity";

    /// <summary>The game's id of the offer (the activity screen's UniqueId); null when only the player's list had it.</summary>
    public int? OfferId { get; set; }

    /// <summary>The FM id of the player the offer is about (UniqueId).</summary>
    public int? PlayerId { get; set; }

    public string? PlayerName { get; set; }

    /// <summary>The other club: the one offering for one of the user's players, or the one the user offered to.</summary>
    public TransferClub? Club { get; set; }

    /// <summary>
    /// yyyy-MM-dd, only from the player's offer list: the day a transfer or loan offer was made (seen live in 27.2.0), and for a
    /// contract-end approach the day the contract ends.
    /// </summary>
    public string? Date { get; set; }

    /// <summary>The offer's type as the game writes it, in the game's language (e.g. "Transferência" in Portuguese).</summary>
    public string? Type { get; set; }

    /// <summary>The game's number for the type (1 seen live for a transfer); only the activity screen sends it.</summary>
    public int? TypeId { get; set; }

    /// <summary>
    /// The total transfer cost. From the transfer activity screen: amount is the game's number, display its text. From
    /// the squad's list the game only sends the text (amount null).
    /// </summary>
    public MoneyValue? Fee { get; set; }

    /// <summary>The wage offered, as the game's text only (e.g. "2.7m R$ p/m").</summary>
    public MoneyValue? Wage { get; set; }

    /// <summary>The negotiation stage as the game writes it, in the game's language (Portuguese "Contrato": talks with the player). Only from the activity screen.</summary>
    public string? Status { get; set; }

    /// <summary>The game's number for the stage (8 seen live for "Contract").</summary>
    public int? StatusId { get; set; }

    /// <summary>Whether the offer waits for the user's answer. Only from the activity screen.</summary>
    public bool? RequiresResponse { get; set; }

    /// <summary>Whether the game lets the user reject, cancel or withdraw it now. Only from the activity screen.</summary>
    public bool? CanRejectCancelWithdraw { get; set; }

    /// <summary>
    /// Whether the game lets the user accept it now (its "Accept offer" button). Only from the activity screen. Seen live only as
    /// false on offers already accepted (stage 8); unverified on an offer awaiting the user's answer.
    /// </summary>
    public bool? CanAccept { get; set; }

    /// <summary>Whether the game lets the user stall it (keep it waiting) now. Only from the activity screen.</summary>
    public bool? CanStall { get; set; }

    /// <summary>The terms the activity screen's table shows (text); null when it shows none.</summary>
    public TransferOfferTerms? Terms { get; set; }

    /// <summary>
    /// <see cref="SquadListSource"/> or <see cref="TransferActivitySource"/>. An offer in the player's list that the activity
    /// screen also has keeps <see cref="SquadListSource"/>, with the screen's numbers, stage, answers and terms filled in.
    /// </summary>
    public string Source { get; set; } = string.Empty;
}

/// <summary>
/// An offer's terms as the transfer activity screen's table writes them, in the game's language. For a loan the clauses
/// columns hold its duration and the squad role promised (seen live: "Final de Época", "Jogador Importante"), the options
/// what was agreed ("Não pode ser cancelado", "Pode disputar jogos da Taça"), and the fee note the share of the wage paid
/// ("Ordenados: 80% (90%)"). The screen may hide some clauses (<see cref="MoreClauses"/>).
/// </summary>
public class TransferOfferTerms
{
    /// <summary>The fee column's second line, e.g. the share of the wage for a loan.</summary>
    public string? FeeNote { get; set; }

    /// <summary>The clauses column, empty entries left out.</summary>
    public List<string> Clauses { get; set; } = [];

    /// <summary>The options column, empty entries left out.</summary>
    public List<string> Options { get; set; } = [];

    /// <summary>The duration column (loans).</summary>
    public string? Duration { get; set; }

    /// <summary>The game's count line, e.g. "1 cláusula, 2 opções".</summary>
    public string? Summary { get; set; }

    /// <summary>How many clauses the table doesn't show; null when 0 or not sent.</summary>
    public int? MoreClauses { get; set; }
}
