using FootballManager.Domain.Common;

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

    /// <summary>The contract's wage (the whole contract's, raw and text); null when it doesn't apply or wasn't sent.</summary>
    public MoneyValue? Wage { get; set; }

    /// <summary>The squad role agreed in the contract, in the game's words (e.g. "Jogador Importante").</summary>
    public string? SquadStatus { get; set; }

    /// <summary>The staff's advice on renewing, in the game's words (e.g. "Adiar decisão", "Propor Contrato").</summary>
    public string? RenewalAdvice { get; set; }

    /// <summary>The contract's bonuses; null when the game didn't send them.</summary>
    public List<ContractAddOn>? Bonuses { get; set; }

    /// <summary>The contract's clauses (release clauses among them); null when the game didn't send them.</summary>
    public List<ContractAddOn>? Clauses { get; set; }
}
