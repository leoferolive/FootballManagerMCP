using System.ComponentModel;
using ModelContextProtocol.Server;

namespace McpServer.Tools;

[McpServerToolType]
public static class PlayersTools
{
    [McpServerTool(Name = "get_player", Title = "Player profile", ReadOnly = true, OpenWorld = false)]
    [Description("Get one player's full profile from the user's running Football Manager 27 save, whoever he plays for, " +
                 "respecting the game's fog of war. Always: the fields get_scouted_players gives (club, nation, positions " +
                 "as text, foot with each foot's strength, the scouts' best position and role in and out of possession as the " +
                 "game's English keys, grade and verdict, current and potential ability stars as 0-20 values or ranges, " +
                 "knowledge level (how complete the scouting REPORT is, not whether the attributes are visible: a player of a known league can show exact attributes at 0/5; left out for the club's own players), estimated value and wage ranges, strongest and weakest areas, shortlisted or being " +
                 "scouted, statuses) plus his public bio (date of birth, age, heightCm, nationalities, home-grown nations, " +
                 "natural position, positionCodes as FM's English codes, personality, media description and handling, traits " +
                 "when scouted), international caps and goals, career appearance and goal totals (all and league), average " +
                 "rating, any current injury (what, cause, expected return, the Medical Centre's advice on minutes), loan " +
                 "status and the clubs of a loan, how many clubs are interested and how many offers he has, the end of a " +
                 "trial, and his contract summary: kind, term, end date (none for amateur terms), wage and fullWage " +
                 "{amount, display} (display is the game's text in the user's currency, quote it; amount is the game's raw " +
                 "number, NOT the user's currency; wage is what the user's club would pay and can be absent for another " +
                 "club's player, fullWage is the whole contract's), value estimate, asking price {amount}, transfer status. " +
                 "Optional: includeAttributes (1-20, ranges while scouting is partial, left out when masked), includeStats " +
                 "(this season's appearances, minutes, goals, assists, xG, xA, key passes, pass %), includeReport (the " +
                 "latest scout or coach report: pros, cons, expected fee, wage, interest). A player of the user's own squad " +
                 "also comes with the contract's squad role, the staff's renewal advice, bonuses and clauses (see " +
                 "get_player_promises for promises). Text is in the game's display language. A value the game hasn't sent is " +
                 "left out or listed in warnings, never a made-up zero. The player is found where the tools have listed him: " +
                 "the user's squad, scouting lists and player search results are quick; a player from get_competition_stats, " +
                 "get_expiring_contracts_by_league or search_database is found where they listed him (a few seconds; " +
                 "search_database's box is the last resort and can retype the query there). Fails with a 503 when the game " +
                 "isn't running or no save is loaded, and with a 400 naming what to do when no list holds the player.")]
    public static async Task<string> GetPlayer(
        IHttpClientFactory httpFactory,
        [Description("The player's FM id, from get_squad, get_scouted_players, get_competition_stats, " +
                     "get_expiring_contracts_by_league or search_database.")]
        int playerId,
        [Description("Include the attributes (1-20, or ranges / left out depending on scouting knowledge). Default true.")]
        bool includeAttributes = true,
        [Description("Include this season's competitive stats (appearances, minutes, goals, xG, xA, ...). Default true.")]
        bool includeStats = true,
        [Description("Include the latest scout or coach report (pros, cons, expected fee/wage, interest). Default true.")]
        bool includeReport = true,
        [Description("Include hidden data: personality attributes and current/potential ability. FM keeps these hidden " +
                     "on purpose and seeing them changes how the game is played, so you MUST ask the user and get " +
                     "their explicit agreement before setting this to true. Without FM's In-Game Editor the game masks " +
                     "them: they come back null and hiddenDataMasked is true.")]
        bool includeHidden = false,
        CancellationToken cancellationToken = default)
    {
        var http = httpFactory.CreateClient("FootballManagerApi");

        var query = $"includeAttributes={includeAttributes.ToString().ToLowerInvariant()}" +
                    $"&includeStats={includeStats.ToString().ToLowerInvariant()}" +
                    $"&includeReport={includeReport.ToString().ToLowerInvariant()}" +
                    $"&includeHidden={includeHidden.ToString().ToLowerInvariant()}";

        var response = await http.GetAsync($"/api/v1/players/{playerId}?{query}", cancellationToken);
        return await response.ReadContentOrError(cancellationToken);
    }
}
