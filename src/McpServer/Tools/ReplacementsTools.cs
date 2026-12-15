using System.ComponentModel;
using ModelContextProtocol.Server;

namespace McpServer.Tools;

[McpServerToolType]
public static class ReplacementsTools
{
    [McpServerTool(Name = "find_replacements", Title = "Replacement audit", ReadOnly = true, OpenWorld = false)]
    [Description("Replacement audit, read live from the game, changing nothing: given one of the user's OWN players (the incumbent), " +
                 "list players of other clubs who produce at least minProduction percent (default 90) of his per-90 numbers on his " +
                 "position group's stats and cost less, ranked. Candidates come from source league (the players of a competition's " +
                 "clubs, the user's league unless competition says otherwise; also carry performanceScore, the mean of their " +
                 "percentiles among the peers), or the user's scouting lists: recommendations, shortlist, search (placed in the group by the position the scouts rate them best in; " +
                 "the search must already be set, see run_player_search). Per candidate: productionRatio (mean of his per-stat ratios to the incumbent's x 100, each capped at 1.5; " +
                 "100 = the same; metricRatios has each, minMetricRatio the lowest of them so an average hiding a stat near 0 shows), wage ({ amount, display }), wageVsIncumbent (his wage / the incumbent's: a unit-free ratio, " +
                 "below 1 = cheaper) and costConfidence: 'known' (the wage his club pays now, from the contract; wageBasis 'club' or 'fullContract'), " +
                 "'estimated' (midpoint of the scouts' wage-demand range, wageBasis 'scoutRangeMidpoint': what he would ask, not what he is paid, " +
                 "wide while little scouted; wageRange has the game's text; known candidates look cheaper than estimated ones, as what he is paid now is usually below what he would ask) or 'unknown' (fog of war: no ratio; listed only with " +
                 "includeUnknownCost, else counted in leftOutUnknownCost). THE RAW AMOUNTS ARE ASSUMED POUNDS STERLING per week like the squad's wages (checked live for the contract wage and the scouts' range " +
                 "in a R$ save; NOT checked for league squad rows; NOT the user's currency): these are ratios, never money; quote wage.display. Only candidates with wageVsIncumbent below maxWageRatio (default 1) " +
                 "are listed; rankBy 'production' (default) or 'cost' (cheapest first), unknown costs last. The stats overlap and one season's " +
                 "rates are noisy: a rough screen (per-90 numbers of different leagues aren't level-adjusted), not a buy recommendation (fit, fee and willingness aren't judged). method has the formulas. " +
                 "With squad (a squad of the user's club, e.g. the Sub-20, from get_club_teams) the candidates are THAT squad's players who can play the group, compared on their own season numbers (no percentile; their league's level isn't adjusted, so read productionRatio as rough), costed by the wage the club pays them; the incumbent stays a first-team player. Bounded: one squad read, one competition's clubs (kept for the game date: the first call of a date takes tens of " +
                 "seconds) or up to candidatesRead scouted players. Errors when the game isn't running.")]
    public static async Task<string> FindReplacements(
        IHttpClientFactory httpFactory,
        [Description("FM id of the incumbent, one of the user's squad (from get_squad).")]
        int playerId,
        [Description("Where candidates come from: league (default), recommendations, shortlist or search.")]
        string? source = null,
        [Description("For league: the competition whose clubs are read, as for get_player_percentiles (a foreign league works); the user's league when left out.")]
        string? competition = null,
        [Description("GK, CB, FB, DM, CM, AM, W or ST. Left out: the incumbent's default group.")]
        string? positionGroup = null,
        [Description("Season minutes a candidate needs, 0-5000; default 900.")]
        int? minMinutes = null,
        [Description("Per-90 stats compared, up to 30 (keys or composites as in get_player_percentiles). Left out: the group's default set.")]
        List<string>? metrics = null,
        [Description("The share of the incumbent's production a candidate needs, in percent, 50-150; default 90.")]
        double? minProduction = null,
        [Description("Candidates cost less than this times the incumbent's wage, 0.1-2; default 1 (cheaper).")]
        double? maxWageRatio = null,
        [Description("Candidates are at most this old, 15-50.")]
        int? maxAge = null,
        [Description("Most candidates listed, 1-30; default 10.")]
        int? limit = null,
        [Description("Also list qualified candidates whose cost is unknown (no wage ratio is given for them); default false.")]
        bool? includeUnknownCost = null,
        [Description("'production' (default: most production first) or 'cost' (lowest wageVsIncumbent first).")]
        string? rankBy = null,
        [Description("For a scouting source: most players read, 10-200; default 100.")]
        int? candidatesRead = null,
        [Description("A squad of the user's club whose players are the candidates (instead of a league or a scouting list): its key (first, youth1, youth2, reserves, team<id>), team id or name, from get_club_teams. Don't combine with source. Left out: candidates come from source.")]
        string? squad = null,
        CancellationToken cancellationToken = default)
    {
        var http = httpFactory.CreateClient("FootballManagerApi");
        var parts = new List<string> { $"playerId={playerId}" };
        parts.AddRange((metrics ?? []).Select(metric => $"metrics={Uri.EscapeDataString(metric)}"));

        void Add(string name, object? value)
        {
            if (value is string { Length: > 0 } text)
            {
                parts.Add($"{name}={Uri.EscapeDataString(text)}");
            }
            else if (value is not null and not string)
            {
                parts.Add($"{name}={Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture)}");
            }
        }

        Add("squad", string.IsNullOrWhiteSpace(squad) ? null : squad.Trim());
        Add("source", string.IsNullOrWhiteSpace(source) ? null : source);
        Add("competition", string.IsNullOrWhiteSpace(competition) ? null : competition);
        Add("positionGroup", string.IsNullOrWhiteSpace(positionGroup) ? null : positionGroup);
        Add("minMinutes", minMinutes);
        Add("minProduction", minProduction);
        Add("maxWageRatio", maxWageRatio);
        Add("maxAge", maxAge);
        Add("limit", limit);
        Add("includeUnknownCost", includeUnknownCost is true ? "true" : null);
        Add("rankBy", string.IsNullOrWhiteSpace(rankBy) ? null : rankBy);
        Add("candidatesRead", candidatesRead);

        var response = await http.GetAsync($"/api/v1/squad/replacements?{string.Join('&', parts)}", cancellationToken);
        return await response.ReadContentOrError(cancellationToken);
    }
}
