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
                 "running. With several games configured (PC and Steam Deck, only one connected at a time) it also " +
                 "has target {name, active, conflict, connected}: name is the device this was read from. If " +
                 "target.conflict is true, two games are connected: tell the user to close one (the warnings say which; " +
                 "if both hold the same save there is a risk of Syncthing conflicts), because until then changes are " +
                 "refused and so are reads made through these tools (only the API itself takes a named target).")]
    public static async Task<string> GetGameStatus(IHttpClientFactory httpFactory, CancellationToken cancellationToken = default)
    {
        var http = httpFactory.CreateClient("FootballManagerApi");
        var response = await http.GetAsync("/api/v1/status", cancellationToken);
        return await response.ReadContentOrError(cancellationToken);
    }

    [McpServerTool(Name = "get_game_targets", Title = "Game targets", ReadOnly = true, OpenWorld = false)]
    [Description("List the games the MCPFM API can reach (e.g. pc and deck), changing nothing: for each target its name, " +
                 "whether its plugin answers (reachable), whether a save is loaded (saveLoaded, saveName), the game's " +
                 "version, busy (the last probe got no answer in time: the game busy processing, or unreachable; a game " +
                 "that was connected keeps counting as connected for a while, and for as long as a request of the API runs " +
                 "on it), whether it is the active one (active: the only game connected, with a save loaded) and whether it " +
                 "conflicts with another (conflict). Only one game may be connected at a time: with none, requests that need " +
                 "the game fail; with two, changes are refused and the top-level warning says which to close (and warns " +
                 "strongly when both hold the same save, because of Syncthing). With a single configured bridge it lists one " +
                 "target, \"default\". Tokens are never shown.")]
    public static async Task<string> GetGameTargets(IHttpClientFactory httpFactory, CancellationToken cancellationToken = default)
    {
        var http = httpFactory.CreateClient("FootballManagerApi");
        var response = await http.GetAsync("/api/v1/targets", cancellationToken);
        return await response.ReadContentOrError(cancellationToken);
    }
}
