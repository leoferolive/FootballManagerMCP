namespace FootballManager.Infrastructure.Dtos.Transfers;

/// <summary>
/// A contract's bonuses or clauses as its screen lists them (FullContract.ContractBonuses, FullContract.ContractClauses): text
/// only, in the game's language.
/// </summary>
internal sealed class BridgeAddOnListDto
{
    public List<BridgeAddOnDto>? List { get; set; }
}

internal sealed class BridgeAddOnDto
{
    public string? AddOnNameString { get; set; }
    public string? AddOnValueString { get; set; }
    public string? AddOnAdditionalInfoString { get; set; }
    public bool? IsDisabled { get; set; }
}
