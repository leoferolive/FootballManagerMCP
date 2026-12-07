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

    /// <summary>The FM id of the player the offer is about (UniqueId).</summary>
    public int? PlayerId { get; set; }

    public string? PlayerName { get; set; }

    /// <summary>The other club: the one offering for one of the user's players, or the one the user offered to.</summary>
    public TransferClub? Club { get; set; }

    /// <summary>yyyy-MM-dd. Only the squad's list dates an offer (for a contract-end approach, when the contract ends); null otherwise.</summary>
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

    /// <summary><see cref="SquadListSource"/> or <see cref="TransferActivitySource"/>.</summary>
    public string Source { get; set; } = string.Empty;
}
