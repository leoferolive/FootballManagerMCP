namespace FootballManager.Domain.Transfers;

/// <summary>
/// A player's transfer (or loan) status as his club has set it. <see cref="Category"/> is the game's own number; text and
/// hint are in the game's display language.
/// </summary>
public class TransferStatusInfo
{
    /// <summary>Category seen live as 0 with the text "Listed" and as 2 with "Undefined" (not set). Any other number is unverified.</summary>
    public const int ListedCategory = 0;

    /// <summary>Category seen live with the text "Undefined": nothing set. It can still carry a hint about what the club intends.</summary>
    public const int UndefinedCategory = 2;

    public int? Category { get; set; }

    /// <summary>E.g. "Listed" or "Undefined".</summary>
    public string? Text { get; set; }

    /// <summary>The game's note under the status, e.g. why the club wants to list him.</summary>
    public string? Hint { get; set; }
}
