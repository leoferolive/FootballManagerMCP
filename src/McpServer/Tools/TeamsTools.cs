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
                 "matches: its record overall, home and away (results, goals, xG; the xG sums cover only the matches " +
                 "the game kept xG for, which matchesWithExpectedGoals counts, and are absent when it kept none); its style per match overall, at " +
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
                 "fewer matches than the record. When the game was too busy to answer some values, even after a " +
                 "second read, 'unanswered' lists them and parts of the report may be blank: read the team again. " +
                 "Team and player names are in the game's display language. Reading a " +
                 "team briefly makes it the game's current team, and the user's own is put back at the end: don't run " +
                 "it alongside set_tactic. Returns an error when the game isn't running.")]
    public static async Task<string> GetTeam(
        IHttpClientFactory httpFactory,
        [Description("The team's name as the game writes it, in its display language (e.g. 'Barcelona' or 'Sporting' " +
                     "as the game spells it); case and accents don't matter, and part of the name works when it's unambiguous. Or the " +
                     "team's FM id, which also works for any club search_database has found. An unknown name returns the closest " +
                     "teams of the user's competitions with their ids.")]
        string team,
        [Description("Per-90 stat groups to add for every squad player, any of: shooting, creating, passing, defending, " +
                     "pressing, aerial, physical, goalkeeping, discipline (several allowed). " +
                     "shooting (goals, xG, non-penalty xG, shots, shots on target and shots from outside the box per 90, plus " +
                     "npxG+xA per 90), creating (assists, xA, key passes, chances created, dribbles, crosses attempted and " +
                     "completed per 90, cross completion %, fouls won, open-play crosses attempted and completed in total and per 90), passing " +
                     "(progressive passes, passes attempted and completed in total and per 90, pass completion % from the totals), defending " +
                     "(tackles completed and attempted per 90, tackle %, key tackles, interceptions, blocks, shots blocked, clearances, " +
                     "possession won and lost, fouls made, goal mistakes), pressing (pressures attempted and completed per " +
                     "90 and the success %), aerial (header attempts and headers won per 90, header %, key headers), physical " +
                     "(km run and sprints per 90) and goalkeeping (saves and saves per 90, held, parried and tipped, save % and " +
                     "the save % the shots faced were worth, xG prevented in total and per 90, clean sheets, goals conceded " +
                     "per 90, penalties faced and saved; only for players who faced shots) and discipline (yellow and red cards, " +
                     "offsides, in total and per 90, all competitions of the season). shooting also has shots on target %, " +
                     "penalties taken and scored, goals from outside the box and from direct free kicks, and free-kick shots (totals). " +
                     "Each player gets a statGroups block: 'usage' first (appearances, startingAppearances, subAppearances, playerOfTheMatchAwards, averageRating, heightCm, minutes, detailed: whether the game tracked " +
                     "his running and possession, and distanceKmPer90: an outfield player under about 9 has only partial " +
                     "tracking), then each group. Season numbers, all competitive matches for the club together; rates are " +
                     "exact (total / minutes x 90) and percentages run 0-100. A zero is a real zero. A group that's missing " +
                     "means the game didn't track it for that player (detailed false drops pressing, passing, physical and " +
                     "defending) or wasn't asked for. Under 90 minutes only 'usage' comes, and below ~900 minutes a rate " +
                     "still misleads. Adds about 0.15 KB per player per group (all nine: about 45 KB for a squad of " +
                     "40-46), so ask only for the groups the question needs. Leave empty for none.")]
        List<StatGroup>? statGroups = null,
        CancellationToken cancellationToken = default)
    {
        var http = httpFactory.CreateClient("FootballManagerApi");

        var query = string.Join('&', (statGroups ?? []).Select(group => $"statGroups={group.ToString().ToLowerInvariant()}"));

        var response = await http.GetAsync($"/api/v1/teams/{Uri.EscapeDataString(team)}?{query}", cancellationToken);
        return await response.ReadContentOrError(cancellationToken);
    }
}
