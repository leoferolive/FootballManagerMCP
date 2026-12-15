namespace FootballManager.Infrastructure.Constants;

// Paths to other teams. The game has no lookup by id, so a team is reached through a list holding it: the user's
// league, or a competition of one of the user's fixtures. The plugin's selectors pick a list item by index
// ("Club.MainTeam.Division.TeamList[3]"), cheaper than by property since it reads no item; a competition's team list
// keeps its order whatever team is passed. Paths start from the club's main team, not Human.Team, which reading
// another team switches (see TeamContext).
internal static class TeamConstants
{
    public const string OwnTeam = "Club.MainTeam";
    public const string OwnTeamIdPath = OwnTeam + ".UniqueId";

    // The club's players on loan elsewhere: they are not in the squad list but the game lets the user read them.
    public const string OutOnLoan = "Club.PlayersOutOnLoan";

    // On such a player, verified live (FM27 27.2.0): the club he is on loan at, and the day the loan ends. "Club.Name" answers the
    // same club here, but LoanClub is the one that says what it means.
    public const string LoanClubName = "LoanClub.Name";
    public const string LoanEndDate = "LoanContract.EndDate";
    public const string LeagueTeams = OwnTeam + ".Division.TeamList";
    public const string LeagueName = OwnTeam + ".Division.Name";
    public const string OwnFixtures = OwnTeam + "." + FixtureList;
    public const string CompetitionTeams = "Competition.TeamList";

    // Under a person: his club's division, and its teams (the league a scouted player plays in).
    public const string PersonDivision = "Club.MainTeam.Division";
    public const string TeamList = "TeamList";

    // On a team record.
    public const string FixtureList = "FixtureList";
    public const string Players = "Players";
    public const string DivisionName = "Division.Name";

    // A club's first team, for a club found with the game's search (on the game root).
    public const string MainTeam = "MainTeam";

    // The team a past match's lineup is read for (PastMatchPlayerTacticData), as the game's screens pass it. Passing a
    // team this way makes it the user's current team (Human.Team, and with it the active tactic) until another team is
    // passed: after reading another team, the user's own goes back, from the club's main team, which doesn't change.
    public const string TeamContext = "team";

    // The club's squads are the list Club.Teams (verified live, FM27 27.2.0, save Ituano: the first team, then "Sub-20" and "Sub-17"; each
    // item is a team of its own, with PlayerCount). The first team is the item whose id is the main team's, not index 0 by assumption.
    // These answer which of the list's teams is the highest and second-highest youth team, and the reserves (the last answers nothing
    // for a club without them): they only give the squads a key that doesn't change.
    public const string ClubTeams = "Club.Teams";
    public const string HighestYouthTeam = "Club.HighestLevelYouthTeam";
    public const string SecondYouthTeam = "Club.SecondHighestLevelYouthTeam";
    public const string ReservesTeam = "Club.ReservesTeam";
    public const string PlayerCount = "PlayerCount";

    public static string Item(string listPath, int index)
    {
        return $"{listPath}[{index}]";
    }
}
