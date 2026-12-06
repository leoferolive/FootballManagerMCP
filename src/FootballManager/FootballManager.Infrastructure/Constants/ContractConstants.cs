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
    public const string Wage = "ContextContractWeeklyWage";
    public const string TransferValue = "TransferValueRange";
    public const string TransferStatus = "TransferStatusDetails";

    // Also verified live on the squad's players: whether a new contract can be offered, and how many transfer offers
    // other clubs have on him (the offers' details are a separate, not yet read, list).
    public const string CanBeOffered = "CanBeOfferedContract";
    public const string ActiveOffersCount = "ActiveTransferOffersCount";

    public static readonly string[] Properties =
    [
        EndDate, HasEndDate, Type, Status, Wage, TransferValue, TransferStatus
    ];

    // What the squad read asks for: the contract screen's paths and the two above.
    public static readonly string[] SquadProperties = [.. Properties, CanBeOffered, ActiveOffersCount];
}
