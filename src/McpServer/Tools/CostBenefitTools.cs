using System.ComponentModel;
using ModelContextProtocol.Server;

namespace McpServer.Tools;

[McpServerToolType]
public static class CostBenefitTools
{
    [McpServerTool(Name = "get_squad_cost_benefit", Title = "Squad cost-benefit", ReadOnly = true, OpenWorld = false)]
    [Description("Set the user's own squad's performance beside what each player costs, read live from the game, changing " +
                 "nothing. For each player: performanceScore (the mean of his percentiles, 0-100, over metricsUsed stats of his " +
                 "position group, exactly the percentiles of get_player_percentiles: peers are the players of the competition's " +
                 "clubs who can play the group with minMinutes, default 900), his wage ({ amount, display }), the game's value " +
                 "text, age and ageStage (young 21 or under, developing 22-23, peak 24-29, veteran 30-32, late 33+, one table " +
                 "for all positions), contractEndDate, contractMonthsLeft (whole months from the game's date) and expiringSoon " +
                 "(6 months or fewer). The inputs are always shown, never only a score. Cost ratios: wageVsSquadMedian = his raw " +
                 "wage / the median raw wage of the squad's players with a known wage (1 = typical); performancePerWage = " +
                 "performanceScore / wageVsSquadMedian, to compare players of this save with each other. THE UNIT OF THE RAW " +
                 "AMOUNTS IS NOT CONFIRMED (rawUnit: hypothesis pounds sterling, wages per week, NOT the user's currency), so " +
                 "these ratios are relative to this squad in this save: never present them as money or compare them with other " +
                 "saves or with a price; quote wage.display for the money. costConfidence is 'known' only when the game gave a " +
                 "wage above zero; 'unknown' players (amateurs, a half-sent contract) have no ratios. A player without a score " +
                 "(too few minutes, not in the competition's clubs) says why in performanceNote. No buy or sell advice and no " +
                 "fixed weights: it returns the numbers, the decision is the user's. Only the user's own squad: players of " +
                 "other clubs and scouted players aren't covered (their wages aren't read yet). The first call of a game date " +
                 "reads every club's squad like get_player_percentiles (tens of seconds, kept for the date); don't run it " +
                 "alongside writes. Returns an error when the game isn't running.")]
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

        var response = await http.GetAsync($"/api/v1/squad/cost-benefit?{string.Join('&', parts)}", cancellationToken);
        return await response.ReadContentOrError(cancellationToken);
    }
}
