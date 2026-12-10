using System.ComponentModel;
using ModelContextProtocol.Server;

namespace McpServer.Tools;

[McpServerToolType]
public static class MatchesTools
{
    [McpServerTool(Name = "get_matches", Title = "Matches", ReadOnly = true, OpenWorld = false)]
    [Description("Get the user's season so far from their running Football Manager 27 save, read live from the game. " +
                 "Returns the record over competitive matches (played, won, drawn, lost, goals and xG for and " +
                 "against), overall and split home/away; every match played in date order; and the next few fixtures. " +
                 "Each match reads from the user's side: date, competition, venue, opponent and their current league " +
                 "position, outcome, goals, xG, possession, shots and shots on target for and against, and the shape " +
                 "the user's team lined up in with the ball (e.g. '4-2-2-2'), which tells which of their tactics was " +
                 "used. Use get_match for one game in depth. Competition names and league positions are in the game's " +
                 "display language. Each match played is about 0.4 KB (a whole season, 40-70 matches, 15-25 KB): to look at a " +
                 "stretch of it, narrow with last, competition, from and to. Those narrow only played and upcoming; the " +
                 "season record (overall, home, away) always covers the whole season, and filteredRecord then gives the " +
                 "record over the matches listed. xG in a record covers only the played matches the game kept xG for (absent " +
                 "when it kept none, never 0), and 'warnings' says when fixtures were left out of the answer because the " +
                 "game sent them incomplete (it may be busy: ask again). Returns an error when the game isn't running or no save is loaded.")]
    public static async Task<string> GetMatches(
        IHttpClientFactory httpFactory,
        [Description("Also list friendlies among the matches played. They never count in the record.")]
        bool includeFriendlies = false,
        [Description("Only the N most recent matches played, after the other filters (e.g. 5 for the last five). " +
                     "Leave out for all of them.")]
        int? last = null,
        [Description("Only matches of this competition, named as the game writes it (in its language, e.g. from the " +
                     "'competition' of a match; case and accents are ignored, and a unique part of the name will do). " +
                     "An unknown name is refused with the competitions that have matches.")]
        string? competition = null,
        [Description("Only matches on or after this date (yyyy-MM-dd).")]
        string? from = null,
        [Description("Only matches on or before this date (yyyy-MM-dd).")]
        string? to = null,
        [Description("False leaves out the next fixtures (upcoming).")]
        bool includeUpcoming = true,
        CancellationToken cancellationToken = default)
    {
        var http = httpFactory.CreateClient("FootballManagerApi");

        var query = new List<string> { $"includeFriendlies={includeFriendlies.ToString().ToLowerInvariant()}" };

        if (last is not null)
        {
            query.Add($"last={last}");
        }

        if (!string.IsNullOrWhiteSpace(competition))
        {
            query.Add($"competition={Uri.EscapeDataString(competition)}");
        }

        if (!string.IsNullOrWhiteSpace(from))
        {
            query.Add($"from={Uri.EscapeDataString(from)}");
        }

        if (!string.IsNullOrWhiteSpace(to))
        {
            query.Add($"to={Uri.EscapeDataString(to)}");
        }

        if (!includeUpcoming)
        {
            query.Add("includeUpcoming=false");
        }

        var response = await http.GetAsync($"/api/v1/matches?{string.Join('&', query)}", cancellationToken);
        return await response.ReadContentOrError(cancellationToken);
    }

    [McpServerTool(Name = "get_match", Title = "Match details", ReadOnly = true, OpenWorld = false)]
    [Description("Get one of the user's matches in depth: the summary (as in get_matches), both teams' numbers (xG, " +
                 "possession, shots, chances created, crosses, passes, progressive and final-third passes, PPDA, " +
                 "tackles, headers, offsides, cards, average rating), both sides' goals with minute, scorer and " +
                 "assister (kind 'Penalty' or 'OwnGoal' when it is one; an own goal counts for the side it was scored " +
                 "for, its scorer is the player who put it into his own net), red cards with minute and player, a " +
                 "penalty shoot-out kick by kick, the player of the match, the user's substitutions (minute, who came " +
                 "off and on, the slot's position, injuries), and the user's players who took part: rating, when a " +
                 "substitute came on and when a player went off (injured, or sent off at his red card's minute), cards, " +
                 "position and role in and out of possession, and their numbers (goals, assists, xG, xA, shots, key " +
                 "passes, clear-cut chances, passes, dribbles, crosses, tackles, interceptions, possession won and " +
                 "lost, aerial duels, distance). For the last five matches it also gives 'analysis', the game's own " +
                 "post-match findings (in its display language). The game keeps no record of tactical changes made " +
                 "during a match: 'lineupRearranged' true says only that it moved starters to other slots (a change of " +
                 "shape, or players swapping places); positions are those the players started in, and a substitute's " +
                 "those of the player he replaced. So ask the user what they changed during the match before judging " +
                 "a tactic on its numbers. Nothing says who replaced whom either: substitutions are paired by minute, " +
                 "and when several were made in the same minute and the slots can't tell them apart they're marked " +
                 "'uncertain' (the players are right, the pairing may not be) and give no position. A substitute who " +
                 "came on and went off again is traced when only one fits, else his minute on is left out. The game " +
                 "doesn't link a player's slots in the two phases either: out-of-possession positions are paired with " +
                 "the starters so that the eleven move least, which matches the tactic's own links. An upcoming match " +
                 "returns just its summary. Roles come as keys (the game's English identifiers, as set_tactic takes " +
                 "them) and names in the game's display language; the name is missing for a player in a position he " +
                 "can't play.")]
    public static async Task<string> GetMatch(
        IHttpClientFactory httpFactory,
        [Description("The match date as yyyy-MM-dd, as get_matches lists it.")]
        string date,
        CancellationToken cancellationToken = default)
    {
        var http = httpFactory.CreateClient("FootballManagerApi");

        var response = await http.GetAsync($"/api/v1/matches/{Uri.EscapeDataString(date)}", cancellationToken);
        return await response.ReadContentOrError(cancellationToken);
    }
}
