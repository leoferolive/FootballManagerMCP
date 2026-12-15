using System.ComponentModel;
using ModelContextProtocol.Server;

namespace McpServer.Tools;

[McpServerToolType]
public static class OppositionTools
{
    [McpServerTool(Name = "get_opposition_report", Title = "Opposition report", ReadOnly = true, OpenWorld = false)]
    [Description("Get the opposition report of any team of the user's league or competitions (or any club found with " +
                 "search_database, by its id), read live from the game, changing nothing: the scout who wrote it, the " +
                 "game's assessment of the next meeting with the user's team, the key player (id and name), strengths and " +
                 "weaknesses (the user's scouts' notes, each a topic and a sentence; empty, with a warning, until the scouts " +
                 "have reported on the team), the injured players (id, name, positions, injury, returnDays and the game's " +
                 "text for the return), the game's line on who is due back before the next fixture, and the suspensions in " +
                 "every competition (id, name, reason, matchesRemaining and the scope of the ban). returnDays and " +
                 "matchesRemaining are the numbers to compare; every other text is the game's, in the game's language: show it, " +
                 "never match on it. Use it before a match to see who the opponent is missing. Reading another team's report " +
                 "briefly makes it the game's current team and the user's own is put back at the end: don't run it alongside " +
                 "set_tactic. Returns an error when the game isn't running or no save is loaded.")]
    public static async Task<string> GetOppositionReport(
        IHttpClientFactory httpFactory,
        [Description("The team's name as the game writes it, in its display language; case and accents don't matter, " +
                     "and part of the name works when it's unambiguous. Or the team's FM id (also for any club " +
                     "search_database has found). An unknown name returns the closest teams with their ids.")]
        string team,
        CancellationToken cancellationToken = default)
    {
        var http = httpFactory.CreateClient("FootballManagerApi");

        var response = await http.GetAsync($"/api/v1/opposition/{Uri.EscapeDataString(team)}", cancellationToken);
        return await response.ReadContentOrError(cancellationToken);
    }
}
