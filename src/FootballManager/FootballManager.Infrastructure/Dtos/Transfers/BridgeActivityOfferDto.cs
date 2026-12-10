using System.Text.Json.Serialization;
using FootballManager.Infrastructure.Constants;

namespace FootballManager.Infrastructure.Dtos.Transfers;

/// <summary>A proposal of the transfer activity screen, with its numbers.</summary>
internal sealed class BridgeActivityOfferDto
{
    [JsonPropertyName(TransferConstants.OfferId)]
    public int? Id { get; set; }

    [JsonPropertyName(TransferConstants.OfferType)]
    public int? Type { get; set; }

    [JsonPropertyName(TransferConstants.OfferTypeText)]
    public string? TypeText { get; set; }

    [JsonPropertyName(TransferConstants.OfferStatus)]
    public int? Status { get; set; }

    [JsonPropertyName(TransferConstants.OfferStatusText)]
    public string? StatusText { get; set; }

    /// <summary>The total transfer cost as a number (0 for a free transfer).</summary>
    [JsonPropertyName(TransferConstants.OfferCost)]
    public decimal? Cost { get; set; }

    /// <summary>The cost as the screen writes it, wrapped in bold tags.</summary>
    [JsonPropertyName(TransferConstants.OfferFeeText)]
    public string? FeeText { get; set; }

    [JsonPropertyName(TransferConstants.OfferWage)]
    public string? Wage { get; set; }

    [JsonPropertyName(TransferConstants.OfferRequiresResponse)]
    public bool? RequiresResponse { get; set; }

    [JsonPropertyName(TransferConstants.OfferCanWithdraw)]
    public bool? CanRejectCancelWithdraw { get; set; }

    [JsonPropertyName(TransferConstants.BuyingClubId)]
    public int? BuyingClubId { get; set; }

    [JsonPropertyName(TransferConstants.BuyingClubName)]
    public string? BuyingClubName { get; set; }

    [JsonPropertyName(TransferConstants.SellingClubId)]
    public int? SellingClubId { get; set; }

    [JsonPropertyName(TransferConstants.SellingClubName)]
    public string? SellingClubName { get; set; }

    [JsonPropertyName(TransferConstants.OfferPlayerId)]
    public int? PlayerId { get; set; }

    [JsonPropertyName(TransferConstants.OfferPlayerName)]
    public string? PlayerName { get; set; }

    [JsonPropertyName(TransferConstants.OfferCanAccept)]
    public bool? CanAccept { get; set; }

    [JsonPropertyName(TransferConstants.OfferCanStall)]
    public bool? CanStall { get; set; }

    // The terms' columns of the activity screen: text, "-" or "" when empty (see TransferConstants).
    [JsonPropertyName(TransferConstants.OfferFeeNote)]
    public string? FeeNote { get; set; }

    [JsonPropertyName(TransferConstants.OfferClauses1)]
    public string? Clauses1 { get; set; }

    [JsonPropertyName(TransferConstants.OfferClauses2)]
    public string? Clauses2 { get; set; }

    [JsonPropertyName(TransferConstants.OfferOptions1)]
    public string? Options1 { get; set; }

    [JsonPropertyName(TransferConstants.OfferOptions2)]
    public string? Options2 { get; set; }

    [JsonPropertyName(TransferConstants.OfferDuration)]
    public string? Duration { get; set; }

    [JsonPropertyName(TransferConstants.OfferTermsSummary)]
    public string? TermsSummary { get; set; }

    [JsonPropertyName(TransferConstants.OfferHiddenClauses)]
    public int? HiddenClauses { get; set; }
}
