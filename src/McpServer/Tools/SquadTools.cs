using System.ComponentModel;
using ModelContextProtocol.Server;

namespace McpServer.Tools;

[McpServerToolType]
public static class SquadTools
{
    [McpServerTool(Name = "get_squad", Title = "Squad", ReadOnly = true, OpenWorld = false)]
    [Description("Get the user's first-team squad from their running Football Manager 27 save, read live from the game. " +
                 "For each player: FM id, name, age, positions (the game's label) with positionCodes (every position as FM's " +
                 "English codes: GK, DL, WBL, DM, AMC, ST, ...), his preferred foot (foot: LeftOnly, Left, RightOnly, Right or " +
                 "Either, with the game's label and how well he uses each foot, 1-20), best role, personality, morale, condition (%, absent " +
                 "while injured), match sharpness (%), injury status, average rating this season, and the statuses the " +
                 "game shows for them (its status icons), each with the game's English key, label and details: " +
                 "injuries and fitness tests, TransferListed, PlayerWaitingOnPromiseForHappiness (with the promise), " +
                 "Wanted (the clubs watching them), AvailableForReserveTeam, reactions to press conferences and team " +
                 "talks, needing a rest, language courses, and so on. Players on trial at the club are in the squad " +
                 "too, with trialUntil, the day their trial ends (end_trials lets them go). Optionally each " +
                 "player's visible attributes (1-20), grouped as technical, mental, physical and goalkeeping; a range " +
                 "like '11-14' means scouting is incomplete. Text values (positions, roles, morale, personality) are in " +
                 "the game's display language; use positionCodes, not positions, to reason about where a player can play. " +
                 "Returns an error when the game isn't running or no save is loaded.")]
    public static async Task<string> GetSquad(
        IHttpClientFactory httpFactory,
        [Description("Include every player's visible attributes. A much larger answer (around 20 KB for a full squad), " +
                     "so only ask for it when attributes matter, e.g. picking a lineup or judging a player.")]
        bool includeAttributes = false,
        [Description("Include hidden data: personality attributes (professionalism, ambition, loyalty, pressure, " +
                     "temperament, ...) and current/potential ability. FM keeps these hidden on purpose and seeing them " +
                     "changes how the game is played, so you MUST ask the user and get their explicit agreement before " +
                     "setting this to true. Without FM's In-Game Editor the game masks them: they come back null and " +
                     "hiddenDataMasked is true.")]
        bool includeHidden = false,
        [Description("Include each player's numbers this season, all competitive matches together: appearances, " +
                     "minutes, goals, assists, xG, non-penalty xG, xG overperformance (goals minus xG; below zero means " +
                     "finishing below the chances' worth), xG per shot (chance quality), xA, shots per 90, shots on " +
                     "target, key passes, chances created and pass completion. For a fuller line per player, including " +
                     "defensive, pressing and goalkeeper numbers per 90, use statGroups.")]
        bool includeStats = false,
        [Description("Per-90 stat groups to add for every player, any of: shooting, creating, passing, defending, " +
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
                     "(appearances, minutes) so every rate can be read against the minutes behind it: below ~900 " +
                     "minutes a per-90 figure misleads. The season's numbers, all competitive matches for the club " +
                     "together; percentages run 0-100. A stat the game answers 0 for is left out (no data for the " +
                     "player's league, or he never did it), and so is the whole block for a player without minutes. " +
                     "Adds about 0.1 KB per player per group (all eight: about 32 KB for a full squad), so ask only for the groups the question needs: " +
                     "defending/pressing for defenders and midfielders, goalkeeping for keepers. Leave empty for none.")]
        List<string>? statGroups = null)
    {
        var http = httpFactory.CreateClient("FootballManagerApi");

        var query = $"includeAttributes={includeAttributes.ToString().ToLowerInvariant()}" +
                    $"&includeHidden={includeHidden.ToString().ToLowerInvariant()}" +
                    $"&includeStats={includeStats.ToString().ToLowerInvariant()}";

        foreach (var group in statGroups ?? [])
        {
            query += $"&statGroups={Uri.EscapeDataString(group)}";
        }

        var response = await http.GetAsync($"/api/v1/squad?{query}");
        return await response.ReadContentOrError();
    }
}
