namespace FootballManager.Infrastructure.Dtos.Transfers;

/// <summary>
/// One entry of a squad player's ActiveTransferOffersList or ActiveTransferOffersAndAllInterestsList, all text in the game's
/// language: the Date is yyyy-MM-dd in the first and as the display writes it in the second; an interest has "-" in the
/// date, cost and type.
/// </summary>
internal sealed class BridgeOfferEntryDto
{
    public BridgeReferenceDto? Club { get; set; }
    public string? Date { get; set; }
    public string? TotalTransferCost { get; set; }
    public string? TransferInterestTypeString { get; set; }
    public string? TransferOfferType { get; set; }
}
