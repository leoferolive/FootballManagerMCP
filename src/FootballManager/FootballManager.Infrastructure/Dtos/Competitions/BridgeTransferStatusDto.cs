namespace FootballManager.Infrastructure.Dtos.Competitions;

/// <summary>A player's transfer status as his club has set it, e.g. "Not set" or "Listed for transfer".</summary>
internal sealed class BridgeTransferStatusDto
{
    /// <summary>The game's number: 0 seen live with "Listed", 2 with "Undefined".</summary>
    public int? TransferStatusCategory { get; set; }

    public BridgeTransferStatusTextDto? TransferStatusDescription { get; set; }
}
