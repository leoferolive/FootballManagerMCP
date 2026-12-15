namespace FootballManager.Infrastructure.Constants;

// On a player: his contract with his club, and what he'd cost. Read in a competition's stats screen and in the squad.
// Verified live in FM27 27.1.1: every path answers for the squad's players (the wage as a number and as written).
internal static class ContractConstants
{
    public const string EndDate = "FullContract.EndDate";
    public const string HasEndDate = "FullContract.HasEndDate";
    public const string Type = "FullContract.ContractType";

    // Whether a loan contract is valid for him: true for a player the club has on loan in.
    public const string LoanIsValid = "LoanContract.IsValid";

    // The status with the contract's kind ("Amateur contract", "Part-time contract"); the type is its term ("Monthly",
    // or a fixed-term contract).
    public const string Status = "FullContract.ContractStatusWithType";

    // What the user's club pays: for a loaned-in player only its share, and "N/D" with 0 for some own players.
    public const string Wage = "ContextContractWeeklyWage";

    // The whole contract's wage, {DisplayValue, SortValue}: SortValue is the raw number, in the same unit as Wage.
    public const string FullWage = "FullContract.Wage";
    public const string TransferValue = "TransferValueRange";
    public const string TransferStatus = "TransferStatusDetails";

    // Also verified live on the squad's players: whether a new contract can be offered, and how many transfer offers
    // other clubs have on him (the offers' details are a separate, not yet read, list).
    public const string CanBeOffered = "CanBeOfferedContract";
    public const string ActiveOffersCount = "ActiveTransferOffersCount";

    // What a renewal needs, read live in FM27 27.2.0 for the 40 players of a squad in one /squad read (issue #23): the squad role
    // agreed ({DisplayValue "Jogador Importante", SortValue 23}), the bonuses and the clauses as the contract screen lists
    // them ({List: [{AddOnNameString, AddOnValueString, AddOnAdditionalInfoString, IsDisabled}], EmptyAddOnListReason}: text
    // only, in the game's language; a release clause is one of the clauses) and the staff's advice on renewing ("Adiar decisão",
    // "Propor Contrato", "Não oferecer contrato"). The player's wage demands (EstimatedWageDemands and the like) stay pending
    // outside a negotiation.
    public const string SquadStatus = "FullContract.AgreedPlayingTime";
    public const string Bonuses = "FullContract.ContractBonuses";
    public const string Clauses = "FullContract.ContractClauses";
    public const string RenewalAdvice = "ContractRenewalDecisionStaffAdviceString";

    // What includeContracts adds in the squad (port of upstream e66d044, alongside what the renewal read above already reads live):
    // the contract's start, and the playing time agreed for a later season, the one he's getting and the game's comparison of the two.
    // A bonuses or clauses list is the game's own ("add-ons"), so every kind it has comes through.
    public const string StartDate = "FullContract.StartDate";
    public const string FutureSquadStatus = "FullContract.FutureAgreedPlayingTime";
    public const string ActualPlayingTime = "FullContract.ActualPlayingTime";
    public const string ComparedWithAgreed = "ExpectedVsPromisedPlayingTimeText";

    // A loan contract of a player on loan out (read in the loanedOut list only; paths from upstream, not yet read live in 27.2.0):
    // its start, his wage during it, the borrowing club's share and fees, and its clauses and options as add-on lists.
    public const string LoanStartDate = "LoanContract.StartDate";
    public const string LoanWage = "LoanContract.Wage";
    public const string LoanWageContribution = "LoanContract.LoanClubWageContribution";
    public const string LoanMonthlyFee = "LoanContract.LoanPlayingMonthlyFee";
    public const string LoanUnusedMonthlyFee = "LoanContract.LoanUnusedMonthlyFee";
    public const string LoanTerms = "LoanContract.LoanClauses.List";
    public const string LoanOptions = "LoanContract.LoanOptions.List";

    public static readonly string[] LoanProperties =
    [
        LoanStartDate, LoanWage, LoanWageContribution, LoanMonthlyFee, LoanUnusedMonthlyFee, LoanTerms, LoanOptions
    ];

    public static readonly string[] RenewalProperties = [FullWage, SquadStatus, Bonuses, Clauses, RenewalAdvice];

    public static readonly string[] Properties =
    [
        EndDate, HasEndDate, Type, Status, Wage, FullWage, TransferValue, TransferStatus
    ];

    // What the cost of another club's player needs (peer squads, scouted players): the wage, the whole contract's wage, the end
    // and the value text; not the contract's kind or the transfer status, which only the contract screen shows.
    public static readonly string[] CostProperties = [Wage, FullWage, EndDate, HasEndDate, TransferValue];

    // What the squad read asks for: the contract screen's paths and the two above.
    public static readonly string[] SquadProperties =
    [
        .. Properties, CanBeOffered, ActiveOffersCount, StartDate, Bonuses, Clauses, SquadStatus, FutureSquadStatus, ActualPlayingTime, ComparedWithAgreed
    ];

    // Gaps that don't make the contract incomplete: a later season's playing time is "-" when none is agreed, and a player
    // who hasn't played has none to compare.
    public static readonly string[] OptionalSquadProperties = [FutureSquadStatus, ActualPlayingTime, ComparedWithAgreed];
}
