namespace FootballManager.Infrastructure.Constants;

// A player's past seasons: lists of one record per season at a club (verified live on FM27 27.1.1; the numbers of a
// record are under its SeasonStat records). The lists are the player's, reached through the place he was found at.
internal static class HistoryConstants
{
    // One entry per season and club, newest first, each with its league line (SeasonStatLeagueOnly) ...
    public const string LeagueSeasons = "CareerStatsPerSeasonLeagueOnly";

    // ... and with a line per kind of competition (SeasonStats). The two lists have the same entries in the same order.
    public const string AllSeasons = "CareerStatsPerSeason";
    public const string SeasonStats = "SeasonStats";

    // False when the game doesn't show the user this player's career.
    public const string CanViewCareerStats = "CanViewCareerStats";

    public const string Year = "SeasonYear";
    public const string Club = "Team.Name";
    public const string Division = "Division.Name";
    public const string Transfer = "SeasonTransferInfo";

    // The fee as a number (verified live on FM27 27.2.0 against the Transfer text): raw pounds sterling; -1 when the game has
    // none to give (no transfer, "Descon."), 0 = no fee paid (a free transfer, "Livre", or a loan without a fee; the text says which). GuaranteedFee and PotentialFee
    // (the add-on split of a deal) are left out: their meaning wasn't established.
    public const string Fee = "Fee";

    public const string LeagueLine = "SeasonStatLeagueOnly";
    public const string LeaguePrefix = LeagueLine + ".";

    // The numbers of a line, named in the record they belong to (LeagueLine for a season's league line, none for one
    // of SeasonStats' lines).
    public const string Type = "Type";
    public const string Appearances = "Appearances";
    public const string Goals = "Goals";
    public const string Assists = "Assists";
    public const string AverageRating = "AverageRating";
    public const string PassCompletionPercentage = "PassCompletionPercentage";
    public const string TacklesWonPer90 = "TacklesWonPer90";
    public const string DribblesMadePer90 = "DribblesMadePer90";
    public const string PlayerOfTheMatchAwards = "PlayerOfTheMatchAwards";
    public const string YellowCards = "YellowCards";
    public const string RedCards = "RedCards";
    public const string CleanSheets = "CleanSheets";
    public const string Conceded = "Conceded";

    public static readonly string[] LineStats =
    [
        Type, Appearances, Goals, Assists, AverageRating, PassCompletionPercentage, TacklesWonPer90, DribblesMadePer90,
        PlayerOfTheMatchAwards, YellowCards, RedCards, CleanSheets, Conceded
    ];

    public static readonly string[] EntryProperties =
    [
        Year, Club, Division, Transfer, Fee, .. LineStats.Select(stat => LeaguePrefix + stat)
    ];

    // Which entry of the other list an entry is, checked before a line is attached to it.
    public static readonly string[] EntryIdentity = [Year, Club];

    public const string TotalLeagueAppearances = "TotalCareerLeagueAppearances";
    public const string TotalLeagueGoals = "TotalCareerLeagueGoals";
    public const string TotalLeagueAssists = "TotalCareerLeagueAssists";
    public const string TotalLeagueAverageRating = "TotalCareerLeagueAverageRating";
    public const string TotalLeagueCleanSheets = "TotalCareerLeagueCleanSheets";
    public const string TotalLeaguePlayerOfTheMatchAwards = "TotalCareerLeaguePlayerOfTheMatchAwards";
    public const string TotalAppearances = "TotalCareerAppearances";
    public const string TotalGoals = "TotalCareerGoals";

    public static readonly string[] PlayerProperties =
    [
        GameConstants.Name, CanViewCareerStats, TotalLeagueAppearances, TotalLeagueGoals, TotalLeagueAssists,
        TotalLeagueAverageRating, TotalLeagueCleanSheets, TotalLeaguePlayerOfTheMatchAwards, TotalAppearances, TotalGoals
    ];

    public static string Entry(string list, int index) => $"{list}[{index}]";
}
