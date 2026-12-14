namespace FootballManager.Domain.Players;

/// <summary>
/// One of the statuses the game shows next to a player (its status icons): a transfer agreed, transfer or loan
/// listed, injured, free agent, watched by other clubs, and so on.
/// </summary>
public class PlayerStatus
{
    /// <summary>The game's English key for it (FM.UI.PlayerStatusFlag), e.g. "FutureTransfer" or "TransferListed"; "Suspended" or
    /// "Ineligible" (ours) for a flagless row the game sends with an IneligibilityReason.</summary>
    public string? Key { get; set; }

    /// <summary>As the game names it, e.g. "Transfer agreed".</summary>
    public string? Label { get; set; }

    /// <summary>The game's details, e.g. the club a player will join and when, or a listing's asking price.</summary>
    public string? Detail { get; set; }

    /// <summary>The game's IneligibilityReason for the status row when it sent one (0 = none; seen live: 1 = suspended for the next match, 24 = a trialist not eligible for the competition).</summary>
    public int? IneligibilityReason { get; set; }
}
