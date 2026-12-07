namespace FootballManager.Domain.Transfers;

/// <summary>What the user sets a squad player's transfer status to: the two entries the game's menu offers.</summary>
public enum TransferListing
{
    /// <summary>"Listed for transfer".</summary>
    Listed,

    /// <summary>"Not set": off the transfer list, nothing decided.</summary>
    NotSet
}

/// <summary>What the user sets a squad player's loan status to: the three entries the game's menu offers.</summary>
public enum LoanListing
{
    /// <summary>"Available for loan".</summary>
    Listed,

    /// <summary>"Not set": off the loan list, nothing decided.</summary>
    NotSet,

    /// <summary>"Unavailable for loan".</summary>
    Unavailable
}
