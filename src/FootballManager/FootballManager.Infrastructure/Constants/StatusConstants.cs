namespace FootballManager.Infrastructure.Constants;

// What the status reads from the plugin: its own /status and /session answers, and the few game paths that say where
// the career stands (the same ones the plugin's WriteGuard reads for a live match).
internal static class StatusConstants
{
    public const string StatusEndpoint = "/status";
    public const string SessionEndpoint = "/session";

    public const string WriteCheckEndpoint = "/write-check";

    /// <summary>How long the plugin's /write-check may take to read the game before it answers.</summary>
    public const int WriteCheckTimeoutMs = 3000;

    // What an old plugin (no /write-check, answered with 404) means for a change: nothing is written until it's updated.
    public const string PluginPredatesWriteCheck =
        "The MCPFM plugin in the game predates this API (no /write-check): update/rebuild the plugin (>= 0.14.0), "
        + "close and reopen the game. Nothing was written.";

    /// <summary>The Continue button's own state, as a plugin query (without its timeoutMs).</summary>
    public static readonly string ContinueQuery = $"/get?root={ContinueRoot}&props={ContinueState}";

    /// <summary>The match being played (the game's Match root): its period and clock.</summary>
    public const string MatchPeriod = "MatchStatePeriod";
    public const string MatchTime = "MatchTime";
    public static readonly string MatchQuery = $"/get?root=Match&props={MatchPeriod},{MatchTime}";

    public const string GameDate = "CurrentGameDate";
    public const string ContinueRoot = "continue";
    public const string ContinueState = "State";

    public const string TeamName = "Team.Name";
    public const string TeamId = "Team.UniqueId";
    public const string OwnTeamId = "Club.MainTeam.UniqueId";
    public const string NextFixture = "Team.NextFixture";
    public const string NextFixtureDate = "Team.NextFixture.FixtureDate";
    public const string LiveMatch = "Team.NextFixture.IsLiveMatch";

    // The game's answer for the fixture of a team with no match left, in place of a fixture.
    public const string NullReferenceType = "SI.Bindable.NullReference";

    // The plugin's answers can wait on the game's main thread, which a processing Continue keeps busy: the status gives
    // up soon rather than hold a caller up to the API's full timeout.
    public const int ReadTimeoutMs = 5000;
    public const int GameAnswerTimeoutMs = 3000;

    // What the compatibility report may spend asking the game for its ids, which the status does within ReadTimeoutMs.
    public const int CompatibilityTimeoutMs = 15000;
}
