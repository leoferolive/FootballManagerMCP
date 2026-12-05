using System.ComponentModel;
using ModelContextProtocol.Server;

namespace McpServer.Tools;

[McpServerToolType]
public static class PercentilesTools
{
    [McpServerTool(Name = "get_player_percentiles", Title = "Player percentiles", ReadOnly = true, OpenWorld = false)]
    [Description("Rank players against their position-group peers in a competition, read live from the game: for each stat, " +
                 "the player's value, his percentile (0-100, higher is ALWAYS better: stats where less is better, such as " +
                 "possession lost, fouls, goal mistakes and goals conceded, are flipped and marked lowerIsBetter), the peers' " +
                 "median and n (peers with the stat). Peers are the players of all the clubs of one competition (the user's " +
                 "league by default, or a competition get_team lists, e.g. a cup) whose first listed position is in the same " +
                 "group (GK, CB, FB, DM, CM, AM, W, ST: wide and wing-back sides are merged) and who have at least " +
                 "minMinutes season minutes (default 900); the whole league is used, not the top 100 of get_competition_stats. " +
                 "Percentile = share of peers beaten, a tie counting half; none is given when fewer than 5 peers have the stat. " +
                 "Without metrics each group gets its default set (e.g. CB: tackles, interceptions, blocks, clearances, " +
                 "headers, progressive passes, possession won/lost, fouls; ST: npxG, goals, shots, xA, dribbles, pressures); " +
                 "metrics takes stat keys as in get_squad's statGroups (e.g. 'pressuresCompletedPer90', 'defending.blocksPer90') " +
                 "or composites; composites=true adds each group's composites to the defaults. Composites (per 90, from the game's " +
                 "own totals, no stat missing): defensiveActionsPer90 = tackles won + interceptions + blocks + clearances; " +
                 "relativeDefensiveActions = defensiveActionsPer90 / the same figure for the average outfield player of his own " +
                 "team (minutes-weighted, from its squad), so 1.2 = 20% more than a typical team-mate, a way to read it " +
                 "against the team's style; effortPer90 = pressures attempted + tackles won + interceptions + sprints; " +
                 "goalsMinusExpectedGoalsPer90 = goals - xG per 90 (penalties are in both). Stats the game didn't track " +
                 "for a player (detailed false: pressing, passing, physical, defending) are listed in unavailable, never as " +
                 "zeros, and the peers without them are left out of that stat's ranking. Players must be in the competition's " +
                 "clubs (else notFound): peers are limited to the user's league and competitions get_team lists; a scouted player " +
                 "of another league can't be ranked, and percentiles of different leagues aren't interchangeable. " +
                 "Early in the season few players reach 900 minutes: a warning says so; lower minMinutes (about 450) and treat " +
                 "the percentiles as rough. positionGroups lists every group a player can play: ask again with positionGroup " +
                 "to rank him in another. The first call of a game date reads every club's squad (about 20 reads, tens of " +
                 "seconds, and the game is busy meanwhile: don't run it alongside writes); later calls the same date use the " +
                 "kept pool (fromCache true). Returns an error when the game isn't running.")]
    public static async Task<string> GetPlayerPercentiles(
        IHttpClientFactory httpFactory,
        [Description("FM ids of the players to rank, 1 to 10 (the id of get_squad, get_team, get_scouted_players, search results).")]
        List<int> players,
        [Description("The competition whose clubs are the peers, named as get_team's 'Competition' lists it in the game's " +
                     "language (case and accents don't matter); the user's league when left out. Must have at most 40 teams.")]
        string? competition = null,
        [Description("GK, CB, FB, DM, CM, AM, W or ST. Left out: the first group each player is listed in (the game gives the " +
                     "positions he can play, not the one he's played most).")]
        string? positionGroup = null,
        [Description("Season minutes the player and his peers need, 0-5000; default 900.")]
        int? minMinutes = null,
        [Description("Stats to rank, up to 30: keys like 'expectedAssistsPer90' or 'creating.expectedAssistsPer90', or composites " +
                     "(defensiveActionsPer90, relativeDefensiveActions, effortPer90, goalsMinusExpectedGoalsPer90). Left out: the " +
                     "group's default set.")]
        List<string>? metrics = null,
        [Description("Add the position group's composites to the default stats (ignored when metrics is given).")]
        bool composites = false,
        CancellationToken cancellationToken = default)
    {
        var http = httpFactory.CreateClient("FootballManagerApi");

        var parts = players.Select(id => $"players={id}")
            .Concat((metrics ?? []).Select(metric => $"metrics={Uri.EscapeDataString(metric)}"))
            .Append($"composites={composites.ToString().ToLowerInvariant()}");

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

        var response = await http.GetAsync($"/api/v1/percentiles?{string.Join('&', parts)}", cancellationToken);
        return await response.ReadContentOrError(cancellationToken);
    }
}
