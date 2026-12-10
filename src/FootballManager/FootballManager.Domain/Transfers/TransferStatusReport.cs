using FootballManager.Domain.Common;

namespace FootballManager.Domain.Transfers;

/// <summary>The user's club's negotiations and the players whose situation calls for attention. Read only.</summary>
public class TransferStatusReport
{
    /// <summary>What the raw amounts are (pounds sterling, checked for wages and offer fees); see <see cref="MoneyValue.RawUnit"/>.</summary>
    public const string RawUnit = MoneyValue.RawUnit;

    /// <summary>The game's date, yyyy-MM-dd; null when it wasn't read (then expiringContracts is empty).</summary>
    public string? GameDate { get; set; }

    /// <summary>The months window expiringContracts used.</summary>
    public int ExpiringWithinMonths { get; set; }

    /// <summary>Formal offers other clubs have made for the user's players.</summary>
    public List<TransferOffer> IncomingOffers { get; set; } = [];

    /// <summary>Clubs interested in the user's players without a formal offer.</summary>
    public List<TransferInterest> Interests { get; set; } = [];

    /// <summary>Players the club has listed for transfer or loan.</summary>
    public List<ListedPlayer> Listed { get; set; } = [];

    public List<ExpiringContract> ExpiringContracts { get; set; } = [];

    /// <summary>Offers the user made; null when they couldn't be read (see the warnings).</summary>
    public List<TransferOffer>? OutgoingOffers { get; set; }

    public List<string> Warnings { get; set; } = [];
}

public class ListedPlayer
{
    public int PlayerId { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool ListedForTransfer { get; set; }
    public bool ListedForLoan { get; set; }
    public TransferStatusInfo? TransferStatus { get; set; }
    public TransferStatusInfo? LoanStatus { get; set; }
}

public class ExpiringContract
{
    public int PlayerId { get; set; }
    public string Name { get; set; } = string.Empty;

    /// <summary>yyyy-MM-dd.</summary>
    public string EndDate { get; set; } = string.Empty;

    /// <summary>Whole months from the game's date to the end date (0 when it ends within the month).</summary>
    public int MonthsLeft { get; set; }

    /// <summary>Whether the user can offer him a new contract now.</summary>
    public bool? CanBeOfferedContract { get; set; }

    public int? ActiveTransferOffersCount { get; set; }

    /// <summary>What a renewal starts from: the contract's wage, squad role, bonuses and clauses, and the staff's advice.</summary>
    public MoneyValue? Wage { get; set; }

    public string? SquadStatus { get; set; }
    public string? RenewalAdvice { get; set; }
    public List<ContractAddOn>? Bonuses { get; set; }
    public List<ContractAddOn>? Clauses { get; set; }
}
