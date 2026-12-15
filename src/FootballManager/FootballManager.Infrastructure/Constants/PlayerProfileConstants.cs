namespace FootballManager.Infrastructure.Constants;

// Paths to a single player's profile beyond what get_scouted_players and get_squad already read. Every read runs with the
// user's manager and team as contexts so FM's fog of war applies:
// - OverallInjuryRisk is left out because FM answers it even for unscouted players.
// - The contract's bonuses, clauses and squad role are only read for the user's own squad (the transfer report's paths).
// - LoanClub.Name stays "pending" when a player isn't on loan, so the public loan details use ContractClub.Name and Club.Name.
// Taken from the upstream project's live reads on FM27 27.1.x; the ones marked in the README as unconfirmed still need a
// check on the current game version.
internal static class PlayerProfileConstants
{
    public const string DateOfBirth = "DateOfBirth";
    public const string Height = "Height";
    public const string Nationalities = "NationalitiesText";
    public const string HomeGrown = "HomeGrownNationsText";
    public const string MediaDescription = "MediaDescription";
    public const string MediaHandling = "MediaHandling";
    public const string Traits = "PlayerTraits";
    public const string ClubId = "Club.UniqueId";
    public const string NaturalPosition = "NaturalPositionShortString";

    public const string InternationalCaps = "PlayerNationalTeamAppearances";
    public const string InternationalGoals = "PlayerNationalTeamGoals";
    public const string CareerAppearances = "TotalCareerAppearances";
    public const string CareerGoals = "TotalCareerGoals";
    public const string CareerLeagueAppearances = "TotalCareerLeagueAppearances";
    public const string CareerLeagueGoals = "TotalCareerLeagueGoals";

    public const string LoanStatus = "LoanStatusDetails";
    public const string LoanIsValid = "LoanContract.IsValid";
    public const string ContractClub = "ContractClub.Name";
    public const string InterestedClubsCount = "ActiveInterestedClubsCount";

    // A current injury is a record with IsActive; its recurrence is a flag of its own.
    public const string CurrentInjury = "CurrentInjury";
    public const string InjuryIsRecurring = "CurrentInjuryIsRecurring";

    // The bio and the public side of his situation: what the game shows for any player, scouted or not.
    public static readonly string[] BioProperties =
    [
        GameConstants.UniqueId, GameConstants.Name, GameConstants.Age, GameConstants.PositionMask, GameConstants.Personality,
        GameConstants.IsInjured, GameConstants.AverageRating, GameConstants.TrialIsValid, GameConstants.TrialEndDate,
        DateOfBirth, Height, Nationalities, HomeGrown, MediaDescription, MediaHandling, Traits, ClubId, NaturalPosition,
        InternationalCaps, InternationalGoals, CareerAppearances, CareerGoals, CareerLeagueAppearances, CareerLeagueGoals,
        LoanStatus, LoanIsValid, TeamConstants.LoanEndDate, ContractClub, ScoutingConstants.ClubName, InterestedClubsCount,
        ContractConstants.ActiveOffersCount, CurrentInjury, InjuryIsRecurring,
        .. ContractConstants.Properties
    ];

    // The contract's private side, only for the user's own squad.
    public static readonly string[] OwnClubProperties =
    [
        GameConstants.UniqueId, ContractConstants.CanBeOffered, ContractConstants.ActiveOffersCount, .. ContractConstants.RenewalProperties
    ];
}
