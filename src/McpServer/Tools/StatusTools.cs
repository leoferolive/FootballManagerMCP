using System.ComponentModel;
using ModelContextProtocol.Server;

namespace McpServer.Tools;

[McpServerToolType]
public static class StatusTools
{
    [McpServerTool(Name = "get_game_status", Title = "Game status", ReadOnly = true, OpenWorld = false)]
    [Description("Get the state of the game and the bridge, changing nothing. Call it at the start of the conversation " +
                 "and before any change. Says whether the plugin answers (plugin.reachable), the game's and the " +
                 "plugin's versions, whether a save is loaded (save.loaded, save.loading, save.name), the in-game " +
                 "date and the user's team (career), the Continue button's state (flow.continueState, e.g. " +
                 "CanContinue or Processing) and whether a match is being played (flow.liveMatch, with flow.matchPeriod and flow.matchTime when live), whether changes " +
                 "would be accepted (writes.allowed, with writes.reason), and which game versions MCPFM has been " +
                 "tested on (compatibility), with warnings to pass on to the user. If writes.allowed is false, don't " +
                 "propose changes; if compatibility.writesTested is false, warn the user before applying any. " +
                 "compatibility.ids says whether the ids MCPFM sends match the game's own names (ok, divergent or " +
                 "unverified, with compatibility.idProblems): if it isn't ok, tell the user before applying changes. " +
                 "With the user's next match today or tomorrow it also reads the starting eleven (one small read) and, when it is empty or " +
                 "incomplete (the game clears it after some matches), adds a warning: re-apply the lineup with set_tactic before the match. " +
                 "plugin.reachable null means the game was busy with another request and wasn't asked: call " +
                 "again shortly. Never fails because of the game (closed, no save, busy): it answers with what it knows, and " +
                 "parts it couldn't read are left out. It returns an error only when the MCPFM API itself isn't " +
                 "running.")]
    public static async Task<string> GetGameStatus(IHttpClientFactory httpFactory, CancellationToken cancellationToken = default)
    {
        var http = httpFactory.CreateClient("FootballManagerApi");
        var response = await http.GetAsync("/api/v1/status", cancellationToken);
        return await response.ReadContentOrError(cancellationToken);
    }
}
