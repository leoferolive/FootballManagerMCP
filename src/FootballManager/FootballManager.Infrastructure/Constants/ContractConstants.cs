namespace FootballManager.Infrastructure.Constants;

// On a player: his contract with his club, and what he'd cost. Read in a competition's stats screen and in the squad.
// Verified live in FM27 27.1.1: every path answers for the squad's players (the wage as a number and as written).
internal static class ContractConstants
{
    public const string EndDate = "FullContract.EndDate";
    public const string HasEndDate = "FullContract.HasEndDate";
    public const string Type = "FullContract.ContractType";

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

    public static readonly string[] Properties =
    [
        EndDate, HasEndDate, Type, Status, Wage, FullWage, TransferValue, TransferStatus
    ];

    // What the cost of another club's player needs (peer squads, scouted players): the wage, the whole contract's wage, the end
    // and the value text; not the contract's kind or the transfer status, which only the contract screen shows.
    public static readonly string[] CostProperties = [Wage, FullWage, EndDate, HasEndDate, TransferValue];

    // What the squad read asks for: the contract screen's paths and the two above.
    public static readonly string[] SquadProperties = [.. Properties, CanBeOffered, ActiveOffersCount];
}
