using System.ComponentModel;
using ModelContextProtocol.Server;

namespace McpServer.Tools;

[McpServerToolType]
public static class PlayerHistoryTools
{
    [McpServerTool(Name = "get_player_history", Title = "Player history", ReadOnly = true, OpenWorld = false)]
    [Description("The past seasons of players, as the game's career screen keeps them, read live: for consistency over one " +
                 "good season and the age curve. For each player (1-10 FM ids), the newest `seasons` (default 3, max 10; a " +
                 "year counts once however many clubs he had in it), newest first, one entry per season and club with the " +
                 "year ('2028', or '26-27' for a season across two calendar years), club, division, the game's transfer text " +
                 "(a loan, a fee such as '560m R$', 'Descon.' for unknown; empty when none), transferFee {amount, display} when the game has a fee number for it (amount is the raw number in pounds, see rawUnit: 0 = no fee paid, a free transfer or a loan without a fee (the text says which); absent when the game has none (-1: no transfer, 'Descon.'); display is the game's text, in the user's currency, so quote it, and may carry text before the value, as 'Empréstimo - 33m R$') and the league line: appearances, goals, assists, " +
                 "average rating, pass completion %, tackles won and dribbles per 90, player-of-the-match awards, yellow and " +
                 "red cards, clean sheets and goals conceded. A season without matches has appearances 0 and the rest left " +
                 "out. Also his league career totals (appearances, goals, assists, average rating, clean sheets, " +
                 "player-of-the-match awards, plus appearances and goals in all competitions), weightedAverageRating (the " +
                 "seasons given, each weighted by its appearances) and ratingTrend ('up', 'down' or 'steady': the newest " +
                 "season against the weighted rating of the older ones given, 0.1 either way; absent with fewer than two " +
                 "seasons that have a rating or when the newest has under 5 appearances, since it may be in progress). leagueOnly=false adds, to each entry, a line per kind of competition the game " +
                 "keeps (league, cup, continental, ... and all together), in the game's language: one more read per season. " +
                 "The game has no xG, pressures or progressive passes for past seasons, only these basics, and a rating " +
                 "is the average of that season's matches, so compare it across competitions with care. The current season " +
                 "(still being played) is the first entry. The player must be reachable like the other player tools: in the " +
                 "user's squad, the scouting lists, a search the user ran or a competition's stats read " +
                 "(else notFound; search_database finds any player in the game). Finding a player through the game's search box can retype a previous search_database query there (screen state only; with an older plugin the guard may refuse it and the call fails). Costs: one extra read per season-and-club entry with leagueOnly=false, plus one list read per player; 10 players by 10 seasons that way can take tens of seconds. A player whose career the game hides from " +
                 "the user (a few players nobody scouted: the game sends no totals) has hidden=true and no seasons or numbers; a low scouting level alone " +
                 "does not hide it. A player of the user's club on loan elsewhere is reachable too. Returns an error when the game isn't running.")]
    public static async Task<string> GetPlayerHistory(
        IHttpClientFactory httpFactory,
        [Description("FM ids of the players, 1 to 10 (the id of get_squad, get_team, get_scouted_players, search_database results).")]
        List<int> players,
        [Description("How many seasons to give, newest first, 1-10; default 3.")]
        int? seasons = null,
        [Description("True (default): the league line of each season. False: also a line per kind of competition (cups, continental), " +
                     "one more read per season.")]
        bool leagueOnly = true,
        CancellationToken cancellationToken = default)
    {
        var http = httpFactory.CreateClient("FootballManagerApi");

        var parts = players.Select(id => $"players={id}")
            .Append($"leagueOnly={leagueOnly.ToString().ToLowerInvariant()}");

        if (seasons is { } count)
        {
            parts = parts.Append($"seasons={count}");
        }

        var response = await http.GetAsync($"/api/v1/playerhistory?{string.Join('&', parts)}", cancellationToken);
        return await response.ReadContentOrError(cancellationToken);
    }
}
