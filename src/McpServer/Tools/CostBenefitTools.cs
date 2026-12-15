using System.ComponentModel;
using ModelContextProtocol.Server;

namespace McpServer.Tools;

[McpServerToolType]
public static class CostBenefitTools
{
    [McpServerTool(Name = "get_squad_cost_benefit", Title = "Squad cost-benefit", ReadOnly = true, OpenWorld = false)]
    [Description("Set the user's OWN squad's performance beside what each player costs, read live from the game, changing " +
                 "nothing. Per player: performanceScore (plain mean of his percentiles over metricsUsed stats of his position " +
                 "group, as get_player_percentiles; NOT a percentile, bunched toward 50; compare within a positionGroup), wage " +
                 "({ amount, display }), age and ageStage, contractEndDate, contractMonthsLeft and expiringSoon (6 months or " +
                 "fewer). Cost: wagePercentileInSquad (0-100 rank among the squad's known wages), performancePercentileInSquad " +
                 "(his score's rank among scored players of his positionGroup, else the whole squad, even when only some players are asked for; performanceRankBasis), valueGap = " +
                 "performancePercentileInSquad - wagePercentileInSquad (positive = ranks higher on the pitch than on the wage scale; " +
                 "indicative) and " +
                 "wageVsSquadMedian (1 = typical). THE RAW AMOUNTS ARE POUNDS STERLING (wages per week; rawUnit; NOT the user's " +
                 "currency): these are ranks and ratios within this squad in this save, never money; quote wage.display. " +
                 "wage is what the user's club pays (a loaned-in player's may be only its share); when the game gives none (N/D) " +
                 "but the whole contract's wage is known, that stands in and the player has wageBasis 'fullContract' (flagged in warnings; it counts in the ranks all the same). " +
                 "costConfidence 'unknown' (no wage above zero) has no cost figures; a player without a score says why in " +
                 "performanceNote. method has the formulas and caveats (overlapping stats, untracked leagues, loaned-in wages). " +
                 "No buy/sell advice. The user's own club only: other clubs and scouted players aren't covered. By default the first team; with squad, another squad of the club (a youth team, the reserves): its wages and wage ranks are within that squad, and its players are ranked against the first-team players of the user's league (or of competition) because the game doesn't say which division a youth squad plays in and youth leagues often lack detailed numbers: a warning says so, and a player with too few minutes (default 900) gets no score, never a zero. The first call of a game " +
                 "date reads every club's squad like get_player_percentiles (tens of seconds, then kept). Errors when the game " +
                 "isn't running.")]
    public static async Task<string> GetSquadCostBenefit(
        IHttpClientFactory httpFactory,
        [Description("FM ids of squad players to include (from get_squad); the whole squad when left out.")]
        List<int>? players = null,
        [Description("The competition whose clubs are the peers, as for get_player_percentiles; the user's league when left out.")]
        string? competition = null,
        [Description("GK, CB, FB, DM, CM, AM, W or ST. Left out: each player's default group.")]
        string? positionGroup = null,
        [Description("Season minutes the player and his peers need, 0-5000; default 900.")]
        int? minMinutes = null,
        [Description("Stats whose percentiles are averaged, up to 30 (keys or composites as in get_player_percentiles). Left out: each group's default set.")]
        List<string>? metrics = null,
        [Description("Which squad of the user's club to look at: its key (first, youth1, youth2, reserves, team<id>), team id, or its name as the game writes it or a part only one squad has (ignoring case, accents and hyphens), from get_club_teams. Left out: the first team, read as ever (no extra reads).")]
        string? squad = null,
        CancellationToken cancellationToken = default)
    {
        var http = httpFactory.CreateClient("FootballManagerApi");

        var parts = (players ?? []).Select(id => $"players={id}")
            .Concat((metrics ?? []).Select(metric => $"metrics={Uri.EscapeDataString(metric)}"))
            .ToList();

        if (!string.IsNullOrWhiteSpace(competition))
        {
            parts.Add($"competition={Uri.EscapeDataString(competition)}");
        }

        if (!string.IsNullOrWhiteSpace(positionGroup))
        {
            parts.Add($"positionGroup={Uri.EscapeDataString(positionGroup)}");
        }

        if (minMinutes is { } minutes)
        {
            parts.Add($"minMinutes={minutes}");
        }

        if (!string.IsNullOrWhiteSpace(squad))
        {
            parts.Add($"squad={Uri.EscapeDataString(squad.Trim())}");
        }

        var response = await http.GetAsync($"/api/v1/squad/cost-benefit?{string.Join('&', parts)}", cancellationToken);
        return await response.ReadContentOrError(cancellationToken);
    }
}
