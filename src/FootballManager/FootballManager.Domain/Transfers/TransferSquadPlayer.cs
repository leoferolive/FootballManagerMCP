namespace FootballManager.Domain.Transfers;

/// <summary>What the transfer report needs of one squad player, as the game gave it.</summary>
public class TransferSquadPlayer
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;

    /// <summary>yyyy-MM-dd; null when the contract has no end date or the game didn't send it.</summary>
    public string? ContractEndDate { get; set; }

    public bool? CanBeOfferedContract { get; set; }
    public int? ActiveTransferOffersCount { get; set; }
    public TransferStatusInfo? TransferStatus { get; set; }
    public TransferStatusInfo? LoanStatus { get; set; }
}
