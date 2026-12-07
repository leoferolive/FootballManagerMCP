using FootballManager.Domain.Scouting;
using FootballManager.Domain.Writes;

namespace FootballManager.Domain.Transfers;

/// <summary>One squad player's transfer and/or loan status set through his menu in the game, or planned by a dry run.</summary>
public class TransferStatusChange
{
    /// <summary>False for a dry run, which only checks.</summary>
    public bool Applied { get; set; }

    public int PlayerId { get; set; }
    public required string PlayerName { get; set; }

    /// <summary>The menu entries picked, as the game labels them, in its language ("Situação de Transferência > Na lista de transferências"): one for the transfer status, one for the loan status.</summary>
    public List<string> Choices { get; set; } = [];

    /// <summary>The game's confirmation text for the entry, shown on the dry run. Sending the entry as the menu does not open the dialog.</summary>
    public string? Confirmation { get; set; }

    /// <summary>His statuses as the game held them before the change.</summary>
    public PlayerTransferStatuses? Before { get; set; }

    /// <summary>His statuses as the game reads back after the change; null on a dry run.</summary>
    public PlayerTransferStatuses? After { get; set; }

    /// <summary>The change was sent, but the game stopped answering or didn't show it afterwards: whether it took isn't known.</summary>
    public bool Unconfirmed { get; set; }
}

/// <summary>Transfer and loan statuses set through the players' menus in the game, or planned by a dry run.</summary>
public class TransferStatusChanges
{
    public bool Applied { get; set; }
    public TransferListing? Transfer { get; set; }
    public LoanListing? Loan { get; set; }
    public List<TransferStatusChange> Players { get; set; } = [];

    /// <summary>Players left out: already as asked, not at the club, or a menu that isn't the expected one.</summary>
    public List<SkippedPlayer> Skipped { get; set; } = [];

    public List<int> NotFound { get; set; } = [];
    public List<string> Notes { get; set; } = [];
    public int Failed { get; set; }
    public int Unknown { get; set; }
    public int NotSent { get; set; }

    public StepCounts Counts => new()
    {
        Planned = Applied ? 0 : Players.Count,
        Done = Players.Count(player => player.Applied && !player.Unconfirmed),
        Failed = Failed,
        Unknown = Unknown + Players.Count(player => player.Unconfirmed),
        NotSent = NotSent
    };

    public string Summary => Counts.Describe();
}
