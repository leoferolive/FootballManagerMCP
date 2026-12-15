using System.ComponentModel;
using ModelContextProtocol.Server;

namespace McpServer.Tools;

[McpServerToolType]
public static class PercentilesTools
{
    [McpServerTool(Name = "get_player_percentiles", Title = "Player percentiles", ReadOnly = true, OpenWorld = false)]
    [Description("Rank players against their position-group peers in a competition, read live from the game: for each stat, " +
                 "the player's value, his percentile (0-100, higher is ALWAYS better: stats where less is better, such as " +
                 "possession lost, fouls, goal mistakes per 90 and goals conceded, are flipped and marked lowerIsBetter), the " +
                 "median of the peers' values and his own, and n (the values behind it, his included; rough:true under 10). " +
                 "Peers are the players of all the clubs of one competition who CAN play the group (GK, CB, FB, DM, CM, AM, W, ST: both sides merged; a " +
                 "player can be a peer in several groups) and have at least minMinutes season minutes (default 900); the whole " +
                 "league is used, not the top 100 of get_competition_stats. The player's own group is, of the ones he can play, " +
                 "the first of CB, DM, CM, AM, ST, FB, W (a 'D (RC)' is ranked as a CB, an 'AM (RLC)' as an AM, 'DM, M (C)' as " +
                 "a DM): the game gives the positions he can play, not the one he plays most, so check positionGroups and ask " +
                 "again with positionGroup when the label is wrong (a winger listed 'AM (RL), ST', a full-back who plays as a " +
                 "centre-back). Percentile = share of values beaten, a tie counting half; none is given with fewer than 5 values " +
                 "(the player's own included). Without metrics each group gets its default set (e.g. CB: tackles, interceptions, " +
                 "blocks, clearances, headers, progressive passes, possession won/lost, fouls; ST: npxG, goals, shots, xA, " +
                 "dribbles, pressures; GK: xG prevented per 90, save % and the save % the shots were worth). metrics takes " +
                 "per-90 or percentage stat keys as in get_squad's statGroups (e.g. 'pressuresCompletedPer90', " +
                 "'defending.blocksPer90', 'goalMistakesPer90') or composites; season totals (saves, cleanSheets, " +
                 "goalMistakes, keyHeaders) are refused, and concededPer90 and savesPer90 only on request (they depend on the " +
                 "team's defence as much as on the goalkeeper). composites=true adds each group's composites to the defaults. " +
                 "Composites (per 90, from the game's own totals, no stat missing): defensiveActionsPer90 = tackles won + " +
                 "interceptions + blocks + clearances; relativeDefensiveActions = defensiveActionsPer90 / the same figure for the " +
                 "average outfield player of his own team (minutes-weighted, from its squad; NOT a possession adjustment: it " +
                 "only says how he compares with his team-mates, 1.2 = 20% more); effortPer90 = pressures attempted + tackles " +
                 "won + interceptions + sprints, a plain sum in which pressures and sprints (about 5-20 per 90) outweigh " +
                 "tackles and interceptions (1-3), so read the single stats too; goalsMinusExpectedGoalsPer90 = goals - xG per " +
                 "90 (penalties are in both); combinedAttackingActionsPer90 = passes attempted + crosses attempted + shots; " +
                 "combinedDefensiveActionsPer90 = tackles attempted + blocks + clearances + interceptions; " +
                 "progressionRate, keyPassRate (open-play key passes), crossCompletedRate and shotRate = progressive passes, key " +
                 "passes, crosses completed or shots per 90 over combinedAttackingActionsPer90 (fractions, 0.1 = 10%); " +
                 "boringPassRate = (passes completed - progressive - key) / it (style, not quality); badPassRate = (passes " +
                 "attempted - completed + crosses attempted - completed) / it (lower is better). Crosses are added to the passes as in " +
                 "Mustermann's spreadsheet; verified live that passes attempted do NOT include crosses (players have more failed crosses than failed " +
                 "passes, impossible if crosses were a subset), so nothing counts twice. Passes and anything built on them are unavailable in leagues without detailed tracking; attackingActionShare and " +
                 "defensiveActionShare = his combined actions per 90 over the team's total in a match (the squad's season " +
                 "totals over its matches, matches = all minutes / 990), so 0.1 = a tenth of what the team does, league " +
                 "reads only, like relativeDefensiveActions; nonPenaltyConversion = (goals - penalties scored) / (shots - " +
                 "penalties taken); the game counts penalties as shots (verified live, #163: they are in shotAttempts, and their xG in expectedGoals); allanEffortScore = a HEURISTIC from the Allan FCL " +
                 "spreadsheet (Box-To-Box 'Placar de Esforco') that mixes season TOTALS and a per-90 RATE: distance km / 100 x 10 + (km per 90) / 12 x 10 + " +
                 "pressures attempted / 100 x 10 + pressures completed / 50 x 10 + tackles won x 10 + key tackles / 0.1 x 10 " +
                 "- goal mistakes x 10, so the total terms (the tackle ones dominate) grow with minutes (compare players with similar " +
                 "minutes, read effortPer90 for a per-90 view); aerialDominanceIndex = the sheet's IDA, header percentage x sqrt(headers won " +
                 "per 90); tackleSuccessWithFouls = tackles won / (tackles attempted + fouls made) in %, the sheet's '% Des'. " +
                 "New per-90 stats rank too: keyHeadersPer90, savesHeldPer90, savesTippedPer90, savesParriedPer90, goalsOutsideBoxPer90, " +
                 "penaltiesTakenPer90, penaltiesScoredPer90, tacklesAttemptedPer90, " +
                 "shotsOnTargetPercentage, passesAttemptedPer90, passesCompletedPer90, passCompletionPercentage, " +
                 "openPlayCrossesAttemptedPer90, openPlayCrossesCompletedPer90, yellowCardsPer90, redCardsPer90, offsidesPer90 " +
                 "(the cards and offsides: lower is better). Stats the game didn't track for a player (detailed false: pressing, passing, " +
                 "physical, defending) are listed in unavailable, never as zeros, and the peers without them are left out of " +
                 "that stat's ranking. Without competition each player is ranked against the league of HIS OWN club (his club's " +
                 "division, at most 40 teams): a scouted player of another league is found where the server finds players (a " +
                 "squad, a scouting list, a competition's stats, or a search_database result) and gets that league's peers; the " +
                 "user's own players get the user's league. Each player carries his competition, and pools lists every pool " +
                 "(competition, teams, clubsRead, playersRead, fromCache); with players of several leagues a warning says " +
                 "percentiles of different leagues aren't comparable. With competition (a name get_team lists, e.g. a cup) all " +
                 "players must be in its clubs (else notFound). A free agent has no league (notFound). Finding a player through the game's search box can retype the " +
                 "query already in the search_database box (screen state only, as in get_player_history). At most 3 leagues per " +
                 "call (the rest: warning 'league limit'); a league the game can't answer for is warned about and its players " +
                 "are notFound. The top-level competition, teams, playersRead and fromCache describe the FIRST pool only: " +
                 "read pools and each player's competition. Early in the " +
                 "season few players reach 900 minutes: a warning says so; lower minMinutes and treat the percentiles as rough. " +
                 "The first call of a game date reads every club's squad of each league used (about 20 reads per league, tens of seconds, and the game is " +
                 "busy meanwhile: don't run it alongside writes); each squad is kept for the game date, so later calls are " +
                 "instant (fromCache true) and a club the game failed to answer for is read again next time (the warning says " +
                 "'N of M clubs read'). The kept squads don't change within a date: pass refresh=true after a match was played " +
                 "or a save reloaded on the same date. A youth or reserve player of the user's club (in no league's clubs) is ranked with the squad parameter: he is read from that squad and ranked against the first-team players of the user's league (or of competition), with a warning, because the game doesn't say which division a youth squad plays in and youth leagues often lack detailed numbers; with the default 900 minutes most youth players come back excluded (minutes), never as zeros: lower minMinutes and read the result as rough. Returns an error when the game isn't running.")]
    public static async Task<string> GetPlayerPercentiles(
        IHttpClientFactory httpFactory,
        [Description("FM ids of the players to rank, 1 to 10 (the id of get_squad, get_team, get_scouted_players, search results).")]
        List<int> players,
        [Description("The competition whose clubs are the peers, named as get_team's 'Competition' lists it in the game's " +
                     "language (case and accents don't matter). Left out: each player is ranked against his own club's league. " +
                     "Must have at most 40 teams.")]
        string? competition = null,
        [Description("GK, CB, FB, DM, CM, AM, W or ST. Left out: each player's default of the groups he can play " +
                     "(CB before FB, DM before CM, AM before W; the game gives the positions he can play, not the one he plays most).")]
        string? positionGroup = null,
        [Description("Season minutes the player and his peers need, 0-5000; default 900.")]
        int? minMinutes = null,
        [Description("Stats to rank, up to 30: keys like 'expectedAssistsPer90' or 'creating.expectedAssistsPer90', or composites " +
                     "(defensiveActionsPer90, relativeDefensiveActions, effortPer90, goalsMinusExpectedGoalsPer90, " +
                     "combinedAttackingActionsPer90, combinedDefensiveActionsPer90, progressionRate, keyPassRate, crossCompletedRate, " +
                     "shotRate, boringPassRate, badPassRate, attackingActionShare, defensiveActionShare, nonPenaltyConversion, " +
                     "allanEffortScore). Left out: the " +
                     "group's default set.")]
        List<string>? metrics = null,
        [Description("Add the position group's composites to the default stats (ignored when metrics is given).")]
        bool composites = false,
        [Description("Read every club's squad again even if it was read on this game date (after a match was played or a save " +
                     "reloaded on the same date). Slow (tens of seconds); leave false otherwise.")]
        bool refresh = false,
        [Description("The squad of the user's club the players are in, for a youth or reserve player: its key (first, youth1, youth2, reserves, team<id>), team id or name, from get_club_teams. Players not in that squad are not ranked (warning). Left out: each player is ranked against the league of his own club.")]
        string? squad = null,
        CancellationToken cancellationToken = default)
    {
        var http = httpFactory.CreateClient("FootballManagerApi");

        var parts = players.Select(id => $"players={id}")
            .Concat((metrics ?? []).Select(metric => $"metrics={Uri.EscapeDataString(metric)}"))
            .Append($"composites={composites.ToString().ToLowerInvariant()}")
            .Append($"refresh={refresh.ToString().ToLowerInvariant()}");

        if (!string.IsNullOrWhiteSpace(competition))
        {
            parts = parts.Append($"competition={Uri.EscapeDataString(competition)}");
        }

        if (!string.IsNullOrWhiteSpace(positionGroup))
        {
            parts = parts.Append($"positionGroup={Uri.EscapeDataString(positionGroup)}");
        }

        if (minMinutes is { } minutes)
        {
            parts = parts.Append($"minMinutes={minutes}");
        }

        if (!string.IsNullOrWhiteSpace(squad))
        {
            parts = parts.Append($"squad={Uri.EscapeDataString(squad.Trim())}");
        }

        var response = await http.GetAsync($"/api/v1/percentiles?{string.Join('&', parts)}", cancellationToken);
        return await response.ReadContentOrError(cancellationToken);
    }
}
