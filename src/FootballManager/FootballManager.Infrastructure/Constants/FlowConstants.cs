namespace FootballManager.Infrastructure.Constants;

// What continue_game reads and presses, besides the status's own paths (StatusConstants): the game's processing flag,
// the messages waiting for an answer and the user's next match date. Names from the issue's live GETs (FM 27.1.1).
internal static class FlowConstants
{
    public const string GameProcessing = "GameProcessing";
    public const string MustRespond = "ManagerResponseRequiredCount";
    public const string NextFixtureDate = "Team.NextFixture.FixtureDate";

    /// <summary>The plugin's /continue: presses the Continue button as a click does (its write guard checks the game first).</summary>
    public const string ContinueEndpoint = "/continue";

    public const string PluginPredatesContinue =
        "The MCPFM plugin in the game has no /continue: update/rebuild the plugin, close and reopen the game. Nothing was pressed.";
}
