namespace FootballManager.Infrastructure.Constants;

// The game's property paths for the match in progress, read from the plugin's "Match" root, which exists while the match
// screen is open. Seen live: the Match's own HomeScore/AwayScore are the fixture's (stale) text, and its possession, shots,
// xG, corners and fouls stay at their starting values; the players' own numbers are what moves.
internal static class LiveMatchConstants
{
    public const string Root = "Match";

    // On the game itself: true while a match is being played.
    public const string IsDuringMatch = "IsDuringMatch";

    public const string HomeScore = "MatchHomeScore";
    public const string AwayScore = "MatchAwayScore";
    public const string Clock = "MatchTime";
    public const string ClockWithoutAddedTime = "MatchTimeWithoutAddedTime";
    public const string Period = "MatchStatePeriod";
    public const string AddedTime = "MatchInjuryTime";
    public const string HomeTeamName = "MatchHomeTeamName";
    public const string AwayTeamName = "MatchAwayTeamName";
    public const string Opponent = "TeamOpponent.Name";
    public const string IsHomeTeamHuman = "IsHomeTeamHuman";
    public const string InvolvesHumanTeam = "InvolvesHumanTeam";
    public const string Competition = "Competition.Name";
    public const string Stadium = "Stadium.Name";
    public const string Attendance = "Attendance";
    public const string Kickoff = "KickoffTime";
    public const string HomeLeaguePosition = "HomeLeaguePosition";
    public const string AwayLeaguePosition = "AwayLeaguePosition";
    public const string Weather = "Weather";
    public const string Rules = "MatchRulesList";

    public static readonly string[] MatchProps =
    [
        HomeScore, AwayScore, Clock, ClockWithoutAddedTime, Period, AddedTime, HomeTeamName, AwayTeamName, Opponent,
        IsHomeTeamHuman, InvolvesHumanTeam, Competition, Stadium, Attendance, Kickoff, HomeLeaguePosition,
        AwayLeaguePosition, Weather, Rules
    ];

    // The 46 match players, home side first (23 each: eleven starters and twelve substitutes). Each item is a small record
    // whose "player" is the match's player; the players' numbers are lists of their own, one per side.
    public const string Players = "MatchPlayers";
    public const string PlayerOfItem = "player";
    public const string HomeStats = "MatchHomeTeamPlayers";
    public const string AwayStats = "MatchAwayTeamPlayers";
    public const int SquadSize = 23;

    public const string PlayerName = "Person.Name";
    public const string SquadNumber = "SquadNumber";
    public const string Condition = "Condition";
    public const string Sharpness = "Sharpness";
    public const string Rating = "MatchRating";
    public const string IsSub = "IsSub";
    public const string IsCaptain = "IsCaptain";
    public const string Goals = "Goals";
    public const string Assists = "Assists";
    public const string Yellow = "YellowCardedInMatch";
    public const string Red = "RedCardedInMatch";
    public const string SubbedOn = "MatchWasSubbedOn";
    public const string CameOnMinute = "CameOnMinute";
    public const string CameOffMinute = "CameOffMinute";

    // Not asked for: MatchWasSubbedOff, IsGoalkeeper, Position and PositionRole never answered on the match players.
    public static readonly string[] PlayerProps =
    [
        PlayerName, SquadNumber, Condition, Sharpness, Rating, IsSub, IsCaptain, Goals, Assists, Yellow, Red, SubbedOn,
        CameOnMinute, CameOffMinute
    ];

    // What the match players' list answers with the match's Tactic as a reference ("ref=Tactic:Tactic", with the contexts), #143:
    // each player's own position and role with the ball (the same bits as the lineup slots' PositionValue and RoleValue), which
    // the lineup slot of a substitute doesn't have (it is zeroed). Without the reference the game leaves them pending. Both teams
    // are listed: the user's own players have a PlayerTeamSelectionIndex of 0 or more (bench included), the opponent's are -1.
    public const string PlayerPosition = "Position";
    public const string PlayerRole = "PositionRole";
    public const string SubbedOff = "MatchWasSubbedOff";

    public static readonly string[] SubstituteProps =
    [
        PlayerName, PlayerPosition, PlayerRole, "PlayerTeamSelectionIndex", SubbedOn, SubbedOff, CameOnMinute, CameOffMinute
    ];

    // A player's numbers (PlayerMatchStats): the mask is the position bits of PositionMasks, with the slot's side.
    public const string StatsName = "Player.Name";
    public const string StatsPosition = "Position";
    public const string StatsRating = "TotalRating";
    public const string Shots = "TotalShots";
    public const string ShotsOnTarget = "ShotsOnTarget";
    public const string ExpectedGoals = "ExpectedGoals";
    public const string PassAttempts = "PassAttempts";
    public const string PassCompleted = "PassCompleted";
    public const string KeyPasses = "KeyPasses";
    public const string FoulsMade = "FoulsMade";
    public const string FoulsAgainst = "FoulsAgainst";
    public const string TackleAttempts = "TackleAttempts";
    public const string TackleCompleted = "TackleCompleted";
    public const string Interceptions = "Interceptions";
    public const string PossessionWon = "PossessionWon";
    public const string PossessionLost = "PossessionLost";
    public const string Corners = "Corners";
    public const string DistanceRan = "DistanceRan";
    public const string TotalSaves = "TotalSaves";

    // The slot he holds now; -1 for a substitute not on, or one who has left.
    public const string SlotIndex = "PlayerTeamSelectionIndex";

    public static readonly string[] StatsProps =
    [
        StatsName, StatsPosition, SquadNumber, StatsRating, Shots, ShotsOnTarget, ExpectedGoals, PassAttempts, PassCompleted,
        KeyPasses, Goals, Assists, FoulsMade, FoulsAgainst, TackleAttempts, TackleCompleted, Interceptions, PossessionWon,
        PossessionLost, Corners, DistanceRan, Yellow, Red, SlotIndex, TotalSaves
    ];

    // What the match players' list read asks of each item's "player".
    public static string OfPlayer(string path) => $"{PlayerOfItem}.{path}";

    // The tactic in use in the match (the match's "Tactic", a MatchTactic), not the saved one: it answers only with the
    // user's manager and team passed as contexts ("contexts=true"), and without the tactics panel open (seen live, #143).
    public const string Tactic = "Tactic";
    public const string TacticName = "Name";
    public const string SubsRemaining = "SubsRemaining";
    public const string StoppagesRemaining = "StoppagesRemaining";
    public const int LineupSize = 11;

    public static readonly string[] TacticProps =
    [
        TacticConstants.MentalityValue, TacticConstants.Mentality, TacticName, SubsRemaining, StoppagesRemaining
    ];
}
