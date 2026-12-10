using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using ModelContextProtocol.Server;

namespace McpServer.Tools;

[McpServerToolType]
public static class FunctionScoresTools
{
    [McpServerTool(Name = "get_function_scores", Title = "Function scores", ReadOnly = true, OpenWorld = false)]
    [Description("Score players 0-100 for a profile YOU give (the server holds no weights: the user's or the skill's presets come as the " +
                 "profile), against a pool of players, read live from the game. profile is {component: weight}: a metric of the " +
                 "get_player_percentiles catalogue (any per-90 or percentage stat key such as 'tacklesCompletedPer90' or " +
                 "'defending.interceptionsPer90', or a composite; every metric added to the catalogue works here with no change), a SUM " +
                 "of metrics as one component written 'interceptionsPer90+blocksPer90' (one weight, one ceiling; a player needs every part), " +
                 "'attr.<Attribute>' (visible attributes 1-20, e.g. attr.Passing; a {min,max} range the scouting still shows counts as its " +
                 "middle and the player is marked estimated; hidden attributes are refused) or 'rating' (the season's average match rating). " +
                 "Weights are above 0. Score = sum(weight x component) / sum(weights present) x 100, component 0-1 with higher always better: " +
                 "metrics where less is better (possession lost, fouls, goal mistakes, goals conceded; and any key in invert) are flipped. " +
                 "A component the player has no value for is NOT zero: it is left out, the rest renormalised, and coverage (share of the " +
                 "weight present) and missing say so. normalization: 'percentile' (default: share of the pool he beats, ties half), 'minmax' " +
                 "(between the pool's lowest and highest), 'zscore' (the normal cumulative of his z-score against the pool) or 'cap' " +
                 "(component = clamp((value - floor) / (cap - floor), 0, 1); caps: {component: ceiling}; a metric without one is normalised by percentile; " +
                 "attributes default to cap 20 and rating to floor 5 and cap 8, i.e. (rating - 5)/3; floors: {component: floor} default 0; " +
                 "with invert it is 1 - that). Pool (pool): 'league' (default; the competition's clubs, as get_player_percentiles; " +
                 "players of other clubs have no attributes), 'search' (the game's player search results: its first scanLimit results are " +
                 "ranked and the best 200 read), 'shortlist', 'recommendations', 'squad' (the user's squad) or 'players' (only the ids " +
                 "given, each read from his own league). The normalisation is over the pool's players with minMinutes (default 900 when the " +
                 "profile has a stat or rating, else 0) who can play positionGroup when given; scouted players' group is the position the " +
                 "scouts rate him best in. Without players every player of the pool is scored (the best `limit`, default 50, are listed; " +
                 "ranks are over all); with players those are scored and a player the pool lacks is in notFound. Output: for each player " +
                 "rank (ties share), score, coverage, estimated, and components {key, weight, raw, normalized, z, estimated}; also the " +
                 "profile as read, poolSize and warnings. Average rating is read for squad and league pools; scouted players have none yet. " +
                 "format 'json' (default), 'table' (columns + rows, lean) or 'csv' (the text itself: header line, ';' between fields, " +
                 "'.' as decimal separator, LF, fields with ; or quotes wrapped in double quotes; warnings follow as '# ' lines; no file is written) with columns: rank, name, age, club, " +
                 "minutes, score, coverage, id, wage, value, rating, any metric/composite/sum, 'attr.<Attribute>'... (default: rank, name, " +
                 "age, club, minutes, score and the profile's components, raw). The first league read of a game date takes tens of seconds " +
                 "(kept for the date afterwards); the search pool reads up to 200 players in full. Returns an error when the game isn't running.")]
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
        [Description("For cap: {component: ceiling}, the value that scores the full mark. A metric without one falls back to percentile.")]
        Dictionary<string, double>? caps = null,
        [Description("For cap: {component: floor}, the value that scores zero (default 0; rating 5): a pass percentage between 60 and 90 is floor 60, cap 90.")]
        Dictionary<string, double>? floors = null,
        [Description("Components where less is better though the catalogue doesn't flip them (any normalization).")]
        List<string>? invert = null,
        [Description("Most players listed when the whole pool is scored, 1-200 (default 50).")]
        int? limit = null,
        [Description("For the search pool: how many of its results to rank before the best 200 are read, 1-1000 (default 500).")]
        int? scanLimit = null,
        [Description("For the league pool: read every club's squad again even if read on this game date (slow). Leave false otherwise.")]
        bool refresh = false,
        [Description("json (default), table or csv.")]
        string? format = null,
        [Description("For table and csv: the keys to write.")]
        List<string>? columns = null,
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

        Add("pool", pool);
        Add("competition", competition);
        Add("positionGroup", positionGroup);
        Add("normalization", normalization);
        Add("format", format);
        Add("minMinutes", minMinutes?.ToString(CultureInfo.InvariantCulture));
        Add("limit", limit?.ToString(CultureInfo.InvariantCulture));
        Add("scanLimit", scanLimit?.ToString(CultureInfo.InvariantCulture));

        if (refresh)
        {
            parts.Add("refresh=true");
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
