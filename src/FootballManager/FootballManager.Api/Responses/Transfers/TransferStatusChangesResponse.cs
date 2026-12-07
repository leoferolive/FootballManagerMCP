using FootballManager.Api.Responses.Scouting;
using FootballManager.Api.Responses.Writes;
using FootballManager.Domain.Transfers;

namespace FootballManager.Api.Responses.Transfers;

public class TransferStatusChangesResponse : PlannedWriteResponse
{
    /// <summary>The players by state in one line, e.g. "3 Done, 1 Failed": read it before the details.</summary>
    public required string Summary { get; set; }

    public required StepCountsResponse Counts { get; set; }

    public bool Applied { get; set; }

    /// <summary>The transfer status asked for; left out when only the loan status was.</summary>
    public TransferListing? TransferStatus { get; set; }

    /// <summary>The loan status asked for; left out when only the transfer status was.</summary>
    public LoanListing? LoanStatus { get; set; }

    /// <summary>The players changed, or who would be on a dry run.</summary>
    public int Count { get; set; }

    public List<TransferStatusPlayerResponse> Players { get; set; } = [];

    /// <summary>Players left out, with the reason (already as asked, not in the squad...).</summary>
    public List<SkippedPlayerResponse>? Skipped { get; set; }

    public List<int>? NotFound { get; set; }

    public List<string>? Notes { get; set; }
}

public class TransferStatusPlayerResponse
{
    public int PlayerId { get; set; }
    public required string Name { get; set; }

    /// <summary>The game's menu entries picked, in its display language ("Transfer status > Listed").</summary>
    public List<string> Choices { get; set; } = [];

    /// <summary>What the game asks the user to confirm, when it asks.</summary>
    public string? Confirmation { get; set; }

    /// <summary>His statuses before the change.</summary>
    public PlayerStatusesResponse? Before { get; set; }

    /// <summary>His statuses as the game reads back after the change; left out on a dry run.</summary>
    public PlayerStatusesResponse? After { get; set; }

    /// <summary>Only sent when true: the change was sent, but the game didn't show it afterwards, so whether it took isn't known.</summary>
    public bool? Unconfirmed { get; set; }
}

public class PlayerStatusesResponse
{
    public TransferStatusValueResponse? Transfer { get; set; }
    public TransferStatusValueResponse? Loan { get; set; }
}

public class TransferStatusValueResponse
{
    /// <summary>The game's number: 0 listed, 2 not set; for a loan also 1 unavailable.</summary>
    public int? Category { get; set; }

    /// <summary>The game's text, in its display language.</summary>
    public string? Text { get; set; }

    public string? Hint { get; set; }
}
