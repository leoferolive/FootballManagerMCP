using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using ModelContextProtocol.Server;

namespace McpServer.Tools;

[McpServerToolType]
public static class FunctionScoresTools
{
    [McpServerTool(Name = "get_function_scores", Title = "Function scores", ReadOnly = true, OpenWorld = false)]
    [Description("Score players 0-100 for a profile YOU give (the server holds no weights; the skill's attribute functions and Allan FCL views come as the request), " +
                 "against a pool of players, read live. profile is {component: weight>0}: a metric of the get_player_percentiles catalogue " +
                 "(any per-90 or percentage stat key or composite; new catalogue metrics work with no change), a SUM 'a+b' of metrics as " +
                 "one component (one weight, one ceiling; flipped only if every part is 'less is better', a mix is refused), " +
                 "'attr.<Attribute>' (visible, 1-20; a scouting range counts as its middle and the player is marked estimated) or 'rating' " +
                 "(season average match rating). Score = sum(weight x component) / sum(weights present) x 100, component 0-1, higher " +
                 "always better: metrics where less is better (and keys in invert) are flipped. A component he has no value for is NOT zero: " +
                 "it is left out and the rest renormalised; coverage and missing say so. normalization: 'percentile' (default), 'minmax', " +
                 "'zscore' (normal cumulative of the z-score) or 'cap' (clamp((value - floor)/(cap - floor), 0, 1); caps/floors per " +
                 "component, floor default 0; a metric with no cap falls back to percentile; attributes default to cap 20, rating to " +
                 "floor 5 / cap 8; where less is better the CAP scores ZERO and the floor the full mark). pool: 'league' (default; " +
                 "the competition's clubs; other clubs' players have no attributes), 'search' (first scanLimit results ranked, best " +
                 "readLimit read), 'shortlist', 'recommendations', 'squad' (the user's first team, or with the squad parameter another squad of the club, e.g. the Sub-20: players are then normalised among that squad's own players, so a score says who is best WITHIN that squad, not against a league) or 'players' (at most 20 ids, each read from his own league). " +
                 "Team-context composites (relativeDefensiveActions, attackingActionShare, defensiveActionShare) need league, players " +
                 "or squad. Normalised over the pool's players with minMinutes (default 900 with a stat or rating, else 0) who can play " +
                 "positionGroup. Without players the whole pool is scored and the best `limit` (50) listed, ranks over all; with players " +
                 "those are scored, others in notFound. Per player: rank, score, coverage, estimated, components {key, raw, normalized, z}; " +
                 "weights are in profile. format 'json', 'table' (columns + rows) or 'csv' (the text itself: header, ';' separator, '.' " +
                 "decimal, LF, '# ' warning lines; no file) with columns: rank, name, age, club, minutes, score, coverage, id, wage, " +
                 "value, rating, valueMin/valueMax/valueMid (the value range as numbers, user's currency), wageAmount (raw GBP/week; price metrics: less is better, usable in derived and ratios), any metric/sum, a derived metric, a ratio, attr.<Attribute> (default: rank, name, age, club, minutes, score and the profile's " +
                 "components). derived defines YOUR own metrics as weighted sums of catalogue metrics (an index of a spreadsheet is data of the " +
                 "request, never code of the server). columnPercentiles adds '<key>.pct' after each numeric column: his percentile among the " +
                 "pool's scored players, 0-100, higher always better: one call gives a spreadsheet-style view (value + place in the pool per column). With pool 'players', a player found through the game's search box can retype the query already in the " +
                 "search_database box (screen state only); a player the game can't read his league for is skipped with a warning (search_database him, then retry). The first league read of a game date takes tens of seconds; search reads up to readLimit players in full.")]
    public static async Task<string> GetFunctionScores(
        IHttpClientFactory httpFactory,
        [Description("The profile: {\"tacklesCompletedPer90\": 0.3, \"interceptionsPer90+blocksPer90\": 0.2, \"attr.Passing\": 0.1, \"rating\": 0.35}. Weights above 0.")]
        Dictionary<string, double> profile,
        [Description("FM ids to score (at most 200). Left out: every player of the pool. Required for pool 'players'.")]
        List<int>? players = null,
        [Description("league (default), search, shortlist, recommendations, squad or players.")]
        string? pool = null,
        [Description("For the league pool: the competition whose clubs are read, as get_player_percentiles takes it; the user's league when left out.")]
        string? competition = null,
        [Description("GK, CB, FB, DM, CM, AM, W or ST: only players who can play it are in the pool and scored.")]
        string? positionGroup = null,
        [Description("Season minutes a player needs, 0-5000. Default 900 when the profile has a stat or rating, else 0.")]
        int? minMinutes = null,
        [Description("percentile (default), minmax, zscore or cap.")]
        string? normalization = null,
        [Description("For cap: {component: ceiling}, the value that scores the full mark; for a component where less is better (or in invert) the ceiling scores ZERO. A metric without one falls back to percentile.")]
        Dictionary<string, double>? caps = null,
        [Description("For cap: {component: floor}, the value that scores zero (default 0; rating 5): a pass percentage between 60 and 90 is floor 60, cap 90.")]
        Dictionary<string, double>? floors = null,
        [Description("Components where less is better though the catalogue doesn't flip them (any normalization).")]
        List<string>? invert = null,
        [Description("Most players listed when the whole pool is scored, 1-200 (default 50).")]
        int? limit = null,
        [Description("For the search pool: how many of its results to rank before the best 200 are read, 1-5000 (default 2000).")]
        int? scanLimit = null,
        [Description("For the search pool: how many of the ranked results are read in full, 1-200 (default 200).")]
        int? readLimit = null,
        [Description("For the league pool: read every club's squad again even if read on this game date (slow). Leave false otherwise.")]
        bool refresh = false,
        [Description("json (default), table or csv.")]
        string? format = null,
        [Description("For table and csv: the keys to write.")]
        List<string>? columns = null,
        [Description("Metrics YOU define: {\"Flair\": {\"chancesCreatedPer90\": 0.45, \"expectedAssistsPer90\": 0.15}}, a weighted sum (weights may be negative, not 0) of catalogue metrics, usable by its name as a profile key, in a sum, in caps/floors/invert and as a column. A player needs every part. At most 20 metrics of 30 parts; a name is letters, digits and '_' and not a stat, composite or column name.")]
        Dictionary<string, Dictionary<string, double>>? derived = null,
        [Description("For table and csv: after each numeric column (metric, sum, derived, attr.*, rating) a '<key>.pct' column: his percentile 0-100 among the pool's scored players (same minutes and position cut), higher always better (less-is-better metrics and invert keys are flipped), the equivalent of a spreadsheet's colour scale. invert may name a column that is not in the profile.")]
        bool columnPercentiles = false,
        [Description("Ratios YOU define: {\"bang\": \"er/valueMid*1000000\"}, 'numerator/denominator' or '.../denominator*scale', each side a catalogue metric, a price metric (valueMin, valueMax, valueMid, wageAmount), rating or a derived metric. Usable by its name as a profile key, in caps/floors/invert and as a column (with .pct). A player missing a side, or with a 0 denominator, has no value. More is better when the sides agree (a metric over a price); when they disagree use invert. This is the cost-benefit mechanism: the performance index of a view over the price; no weights in the server. At most 20.")]
        Dictionary<string, string>? ratios = null,
        [Description("Leave out of the pool players whose value (valueMid: the middle of the game's value range as a number in the USER'S currency, parsed from its text; the game gives no raw value) is above this, e.g. the transfer budget remaining from get_finances' display. Players with no value read stay. Percentiles are then among the affordable ones.")]
        double? maxValue = null,
        [Description("Leave out of the pool players whose wage (wageAmount, raw pounds sterling per week like wageRaw, e.g. get_finances' remaining wage budget raw) is above this. Players with no wage read stay.")]
        double? maxWage = null,
        [Description("Only with pool 'squad': which squad of the user's club to score: its key (first, youth1, youth2, reserves, team<id>), team id, or its name as the game writes it or a part only one squad has (ignoring case, accents and hyphens), from get_club_teams. Left out: the first team, read as ever. Reading another squad doesn't change the game's current team; its warnings (season numbers may count the whole club, unread values) come with the answer.")]
        string? squad = null,
        CancellationToken cancellationToken = default)
    {
        var http = httpFactory.CreateClient("FootballManagerApi");
        var parts = new List<string>();

        void Add(string name, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                parts.Add($"{name}={Uri.EscapeDataString(value)}");
            }
        }

        void Numbers(string name, Dictionary<string, double>? values)
        {
            foreach (var (key, number) in values ?? [])
            {
                Add(name, $"{key}:{number.ToString("R", CultureInfo.InvariantCulture)}");
            }
        }

        Numbers("profile", profile);
        Numbers("caps", caps);
        Numbers("floors", floors);

        foreach (var id in players ?? [])
        {
            parts.Add($"players={id}");
        }

        foreach (var key in invert ?? [])
        {
            Add("invert", key);
        }

        foreach (var column in columns ?? [])
        {
            Add("columns", column);
        }

        foreach (var (name, weights) in derived ?? [])
        {
            foreach (var (metric, weight) in weights)
            {
                Add("derived", $"{name}:{metric}:{weight.ToString("R", CultureInfo.InvariantCulture)}");
            }
        }

        foreach (var (name, expression) in ratios ?? [])
        {
            Add("ratios", $"{name}:{expression}");
        }

        Add("maxValue", maxValue?.ToString("R", CultureInfo.InvariantCulture));
        Add("maxWage", maxWage?.ToString("R", CultureInfo.InvariantCulture));
        Add("pool", pool);
        Add("squad", squad);
        Add("competition", competition);
        Add("positionGroup", positionGroup);
        Add("normalization", normalization);
        Add("format", format);
        Add("minMinutes", minMinutes?.ToString(CultureInfo.InvariantCulture));
        Add("limit", limit?.ToString(CultureInfo.InvariantCulture));
        Add("scanLimit", scanLimit?.ToString(CultureInfo.InvariantCulture));
        Add("readLimit", readLimit?.ToString(CultureInfo.InvariantCulture));

        if (refresh)
        {
            parts.Add("refresh=true");
        }

        if (columnPercentiles)
        {
            parts.Add("columnPercentiles=true");
        }

        var response = await http.GetAsync($"/api/v1/functionscores?{string.Join('&', parts)}", cancellationToken);
        return CsvText.Unwrap(await response.ReadContentOrError(cancellationToken));
    }
}

public static class CsvText
{
    /// <summary>For format csv the API answers {"format":"csv","csv":"..."}: the tool returns the CSV text itself. Anything else is returned as it is.</summary>
    public static string Unwrap(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);

            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("format", out var format) && format.GetString() == "csv"
                && document.RootElement.TryGetProperty("csv", out var csv) && csv.ValueKind == JsonValueKind.String)
            {
                var text = csv.GetString()!;

                // Warnings follow the table as lines starting with '# ', which a reader cuts off.
                return document.RootElement.TryGetProperty("warnings", out var warnings) && warnings.ValueKind == JsonValueKind.Array
                    ? text + string.Concat(warnings.EnumerateArray().Select(w => $"# {w.GetString()}\n"))
                    : text;
            }
        }
        catch (JsonException)
        {
            // Not JSON: as it is.
        }

        return body;
    }
}
