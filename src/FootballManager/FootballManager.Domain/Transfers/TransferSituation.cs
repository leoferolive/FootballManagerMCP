namespace FootballManager.Domain.Transfers;

/// <summary>What the game says about transfers, before the report picks from it (the client's answer).</summary>
public class TransferSituation
{
    /// <summary>The game's date; null when it wasn't read.</summary>
    public DateOnly? GameDate { get; set; }

    public List<TransferSquadPlayer> Players { get; set; } = [];

    /// <summary>Offers on the user's players: their offer lists, plus offers to the user's club on the activity screen.</summary>
    public List<TransferOffer> IncomingOffers { get; set; } = [];

    public List<TransferInterest> Interests { get; set; } = [];

    /// <summary>Offers the user made, from the transfer activity screen; null when that screen couldn't be read.</summary>
    public List<TransferOffer>? OutgoingOffers { get; set; }

    public List<string> Warnings { get; set; } = [];
}
