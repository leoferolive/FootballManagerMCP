namespace FootballManager.Domain.Transfers;

/// <summary>A club's interest in one of the user's players that isn't a formal offer (yet).</summary>
public class TransferInterest
{
    public int? PlayerId { get; set; }
    public string? PlayerName { get; set; }
    public TransferClub? Club { get; set; }

    /// <summary>The game's word for it, e.g. "Active interest" or "Rumoured" (in its display language).</summary>
    public string? Kind { get; set; }
}
