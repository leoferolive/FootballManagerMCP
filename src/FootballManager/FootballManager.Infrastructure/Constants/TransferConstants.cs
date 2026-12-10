namespace FootballManager.Infrastructure.Constants;

// Where the game keeps the club's negotiations. Read live in FM27 27.1.1 (Real Vilanova), read only.
//
// On a squad player: ActiveTransferOffersList holds the formal proposals other clubs have on him (each {Club ref, Date,
// TotalTransferCost, TransferOfferType}: text, in the game's language) and ActiveTransferOffersAndAllInterestsList those
// plus the clubs that only show interest (TransferInterestTypeString says which: "Proposta feita", "Interesse activo",
// "Falada"). LoanStatusDetails is TransferStatusDetails for loans. The club in an entry is only a reference: its name is read
// through a path into the list ("Team.Players[3].ActiveTransferOffersList[0].Club").
//
// On the club: Team.Club.TransferActivity is the transfer activity screen. Its TransferActivityPlayerListAll lists the
// people with a proposal either way; each holds TransferOffers, whose records carry the numbers (type and stage ids, the cost
// as a number) and the clubs. A list read with list= fails on these (the plugin can't capture them as items); the list read as
// a property answers references, and each is read by index in the base path.
internal static class TransferConstants
{
    public const string OffersList = "ActiveTransferOffersList";
    public const string InterestsList = "ActiveTransferOffersAndAllInterestsList";
    public const string LoanStatus = "LoanStatusDetails";

    public const string OwnClub = "Team.Club";
    public const string Activity = "Team.Club.TransferActivity";
    public const string ActivityPlayers = "TransferActivityPlayerListAll";
    public const string ActivityOffers = "TransferOffers";

    public const string Club = "Club";

    // Read on an offer record of the activity screen.
    public const string OfferId = "UniqueId";
    public const string OfferType = "TransferOfferType";
    public const string OfferTypeText = "TransferOfferTypeString";
    public const string OfferStatus = "TransferOfferStatus";
    public const string OfferStatusText = "TransferOfferStatusString";
    public const string OfferCost = "TotalTransferCost";
    public const string OfferFeeText = "TransferActivityTableFeeString1";
    public const string OfferWage = "Wage";
    public const string OfferRequiresResponse = "OfferRequiresResponse";
    public const string OfferCanWithdraw = "CanRejectCancelWithdrawOffer";
    public const string BuyingClubId = "BuyingClub.UniqueId";
    public const string BuyingClubName = "BuyingClub.Name";
    public const string SellingClubId = "SellingClub.UniqueId";
    public const string SellingClubName = "SellingClub.Name";
    public const string OfferPlayerId = "Person.UniqueId";
    public const string OfferPlayerName = "Person.Name";

    // The offer's terms and the answers the game allows, read live in FM27 27.2.0 (issue #24) on the same records: the columns of the
    // activity screen's table (text in the game's language, "-" or "" when empty) and the screen's buttons. For a loan the fee
    // column reads like "<b>2,4m R$ (2,7m R$) p/m</b>" and the second fee line "Ordenados: <b>80% (90%)</b>" (the wage share);
    // the clauses columns held the loan's duration and the squad role promised ("Final de Época", "Jogador Importante"), the
    // options ones "Não pode ser cancelado", "Pode disputar jogos da Taça", the summary "1 cláusula, 2 opções". A transfer
    // without add-ons had "-" and "". The offer's date, deadline and fee breakdown (OfferDate, DeadlineDate, Fee,
    // GuaranteedFee, SellingOnFeePercentage) stay pending on these records: only the offer's own screen has them.
    public const string OfferCanAccept = "CanAcceptOffer";
    public const string OfferCanStall = "CanStallOffer";
    public const string OfferFeeNote = "TransferActivityTableFeeString2";
    public const string OfferClauses1 = "TransferActivityTableClausesString1";
    public const string OfferClauses2 = "TransferActivityTableClausesString2";
    public const string OfferOptions1 = "TransferActivityTableOptionsString1";
    public const string OfferOptions2 = "TransferActivityTableOptionsString2";
    public const string OfferDuration = "TransferActivityTableDurationString";
    public const string OfferTermsSummary = "TransferActivityTableClausesAndOptionsString";
    public const string OfferHiddenClauses = "TransferActivityTableNumHiddenClauses";

    public static readonly string[] ActivityOfferProperties =
    [
        OfferId, OfferType, OfferTypeText, OfferStatus, OfferStatusText, OfferCost, OfferFeeText, OfferWage, OfferRequiresResponse,
        OfferCanWithdraw, BuyingClubId, BuyingClubName, SellingClubId, SellingClubName, OfferPlayerId, OfferPlayerName,
        OfferCanAccept, OfferCanStall, OfferFeeNote, OfferClauses1, OfferClauses2, OfferOptions1, OfferOptions2, OfferDuration,
        OfferTermsSummary, OfferHiddenClauses
    ];

    // What the squad read asks for: the contract's end and offers' count, the transfer and loan status, the two lists, and what
    // a renewal needs to know of the contract (its wage, squad role, bonuses and clauses, and the staff's advice).
    public static readonly string[] SquadProperties =
    [
        GameConstants.UniqueId, GameConstants.Name, ContractConstants.EndDate, ContractConstants.HasEndDate,
        ContractConstants.CanBeOffered, ContractConstants.ActiveOffersCount, ContractConstants.TransferStatus, LoanStatus,
        OffersList, InterestsList, .. ContractConstants.RenewalProperties
    ];
}
