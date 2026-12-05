using System.ComponentModel;
using ModelContextProtocol.Server;

namespace McpServer.Tools;

[McpServerToolType]
public static class TeamsTools
{
    [McpServerTool(Name = "get_team", Title = "Team scouting report", ReadOnly = true, OpenWorld = false)]
    [Description("Get a scouting report on any team of the user's league, or of a competition the user plays in this " +
                 "season (European competitions, cups), or on any club in the world found with search_database (by " +
                 "its id: a club result's id, or a person's clubId), read live from the game. Returns, from the team's competitive " +
                 "matches: its record overall, home and away (results, goals, xG); its style per match overall, at " +
                 "home and away, both 'for' (how it plays) and 'against' (what its opponents manage against it): " +
                 "possession, xG, shots, long shots, chances created, crosses and their completion, passes and " +
                 "completion, progressive and final-third passes, PPDA (opposition passes per defensive action: the " +
                 "lower, the harder it presses), tackles, headers won and fouls; how it lines up: its shapes in and out " +
                 "of possession with how often each was used, and its regular starters with their usual position and " +
                 "role keys in both phases; its squad, as far as the user's scouting knows it, " +
                 "with positionCodes (FM's English position codes), foot (preferred foot with each foot's strength, 1-20) and the season's " +
                 "numbers (appearances, minutes, goals, xG, ...; statGroups adds per-90 defending, pressing, goalkeeper and other " +
                 "numbers for each player); every competitive match " +
                 "from its side with the shapes it played; and its next fixtures. Use it to scout an opponent before " +
                 "setting up a tactic. Some results the game only simulated have no numbers, so averages can cover " +
                 "fewer matches than the record. Team and player names are in the game's display language. Reading a " +
                 "team briefly makes it the game's current team, and the user's own is put back at the end: don't run " +
                 "it alongside set_tactic. Returns an error when the game isn't running.")]
    public static async Task<string> GetTeam(
        IHttpClientFactory httpFactory,
        [Description("The team's name as the game writes it, in its display language (e.g. 'Barcelone' in a French " +
                     "game); case and accents don't matter, and part of the name works when it's unambiguous. Or the " +
                     "team's FM id, which also works for any club search_database has found. An unknown name returns the closest " +
                     "teams of the user's competitions with their ids.")]
        string team,
        [Description("Per-90 stat groups to add for every squad player, any of: shooting, creating, passing, defending, " +
                     "pressing, aerial, physical, goalkeeping (several allowed). " +
                     "shooting (goals, xG, shots and shots on target per 90, shots from outside the box, plus non-penalty xG and " +
                     "npxG+xA per 90), creating (assists, key passes, chances created, dribbles, crosses attempted and " +
                     "completed per 90, cross completion %, plus xA per 90), passing (progressive passes per 90), defending " +
                     "(tackles completed per 90 and tackle %, key tackles, interceptions, blocks, shots blocked, clearances, " +
                     "possession won and lost per 90, goal mistakes), pressing (pressures attempted and completed per 90 and " +
                     "the success %), aerial (header attempts and headers won per 90, header %, key headers), physical " +
                     "(distance in km and sprints per 90) and goalkeeping (saves with their per-90 rate, saves held, " +
                     "parried and tipped, the save % the shots faced were worth, xG prevented in total and per 90, clean " +
                     "sheets, goals conceded per 90). " +
                     "Each comes under statGroups with a 'usage' block " +
                     "(appearances, minutes): below ~900 minutes a per-90 figure misleads. The season's numbers, all " +
                     "competitive matches for the club together; percentages run 0-100. A stat the game answers 0 for " +
                     "is left out, which also happens for players of leagues the game doesn't simulate in detail " +
                     "(progressive passes, pressures and possession won come back empty there). Adds about 0.1 KB per " +
                     "player per group (all eight: about 30 KB for a squad of 46): ask only for the groups the question needs. Leave empty for none.")]
        List<string>? statGroups = null)
    {
        var http = httpFactory.CreateClient("FootballManagerApi");

        var query = string.Join('&', (statGroups ?? []).Select(group => $"statGroups={Uri.EscapeDataString(group)}"));

        var response = await http.GetAsync($"/api/v1/teams/{Uri.EscapeDataString(team)}?{query}");
        return await response.ReadContentOrError();
    }
}
