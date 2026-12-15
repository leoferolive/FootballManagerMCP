using System.ComponentModel;
using ModelContextProtocol.Server;

namespace McpServer.Tools;

[McpServerToolType]
public static class OppositionTools
{
    [McpServerTool(Name = "get_opposition_report", Title = "Opposition report", ReadOnly = true, OpenWorld = false)]
    [Description("Get the opposition report of any team of the user's league or competitions (or any club found with " +
                 "search_database, by its id), read live from the game, changing nothing: the scout who wrote it (often absent: the game rarely answers it), the " +
                 "game's assessment of the next meeting with the user's team, the key player (id and name), strengths and " +
                 "weaknesses (the user's scouts' notes, each a topic and a sentence; empty, with a warning, until the scouts " +
                 "have reported on the team), the injured players (id, name, positions, injury, returnDays and the game's " +
                 "text for the return), the game's line on who is due back before the next fixture, and the suspensions in " +
                 "every competition (id, name, reason, matchesRemaining and the scope of the ban). returnDays and " +
                 "matchesRemaining are the numbers to compare; every other text is the game's, in the game's language: show it, " +
                 "never match on it. Optional include sections add more, each costing more game reads: expectedLineup (the line-up " +
                 "the game expects: shape, each player's English position code and role and duty keys in and out of possession " +
                 "(the same role keys as get_tactics)), tactics (the expected tactical style, its description and its preset " +
                 "team-instruction keys in and out of possession, and the manager's profile: coaching style, likely style, preferred " +
                 "shapes and mentality, personality and tendencies, in the game's words), formations (the Data Hub: the shapes " +
                 "the team used and faced this season, in and out of possession, with minutes, share, starts and chances; get_team " +
                 "gives the shapes of its matches) and goalAnalysis (how it scores and concedes: goals per period of the match, per shot " +
                 "location, per scorer position, assists per location, shot and assist types as {label, value} lists with the game's " +
                 "labels, the game's own findings with its no-data placeholder left out, and its written set-piece notes). " +
                 "Use it before a match to see who the opponent is missing. Reading another team's report briefly " +
                 "makes it the game's current team and the user's own is put back at the end: don't run it alongside " +
                 "set_tactic. Returns an error when the game isn't running or no save is loaded.")]
    public static async Task<string> GetOppositionReport(
        IHttpClientFactory httpFactory,
        [Description("The team's name as the game writes it, in its display language; case and accents don't matter, " +
                     "and part of the name works when it's unambiguous. Or the team's FM id (also for any club " +
                     "search_database has found). An unknown name returns the closest teams with their ids.")]
        string team,
        [Description("Optional sections to add, any of: expectedLineup, tactics, formations, goalAnalysis (several allowed). Default none.")]
        List<string>? include = null,
        CancellationToken cancellationToken = default)
    {
        var http = httpFactory.CreateClient("FootballManagerApi");

        var query = string.Join('&', (include ?? []).Select(section => $"include={Uri.EscapeDataString(section)}"));
        var response = await http.GetAsync($"/api/v1/opposition/{Uri.EscapeDataString(team)}?{query}", cancellationToken);
        return await response.ReadContentOrError(cancellationToken);
    }
}
