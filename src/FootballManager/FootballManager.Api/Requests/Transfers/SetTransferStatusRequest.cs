using FootballManager.Domain.Transfers;

namespace FootballManager.Api.Requests.Transfers;

public class SetTransferStatusRequest : FootballManager.Api.PlanTokens.IPlanCount
{
    /// <summary>The FM ids of players of the user's own squad.</summary>
    public List<int> PlayerIds { get; set; } = [];

    /// <summary>Listed (on the transfer list) or NotSet; left out to leave the transfer status as it is.</summary>
    public TransferListing? TransferStatus { get; set; }

    /// <summary>Listed (available for loan), NotSet or Unavailable; left out to leave the loan status as it is.</summary>
    public LoanListing? LoanStatus { get; set; }

    /// <summary>Optional with the planToken (it carries the count); otherwise needed to apply: how many players the dry run listed.</summary>
    public int? ExpectedPlayers { get; set; }
}
