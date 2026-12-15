using System.Globalization;
using FluentResults;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Domain.FunctionScores;
using FootballManager.Domain.Players;
using FootballManager.Domain.Scouting;

namespace FootballManager.Application.Services;

public interface IFunctionScoresService
{
    /// <summary>Players scored 0-100 for a profile the caller gives, normalised against a pool of players. Reads only.</summary>
    Task<Result<FunctionScoreReport>> GetScoresAsync(FunctionScoresQuery query, CancellationToken cancellationToken = default);
}

/// <param name="Profile">
/// Weight per component: a metric of the percentile catalogue (a stat key or a composite), a sum of metrics written "a+b" (one
/// component, one ceiling), "attr.&lt;Attribute&gt;" (1-20) or "rating" (the season's average match rating). Weights are positive;
/// they come from the caller, the server holds none.
/// </param>
/// <param name="Players">FM ids to score; null or empty to score every player of the pool (for a pool other than players).</param>
/// <param name="Pool">league (default), search, shortlist, recommendations, squad or players (only the ids given).</param>
/// <param name="Competition">For the league pool: the competition whose clubs are read, as for get_player_percentiles; the user's league when null.</param>
/// <param name="PositionGroup">GK, CB, FB, DM, CM, AM, W or ST: only players who can play it are in the pool and scored.</param>
/// <param name="MinMinutes">Season minutes a player needs; null for 900 when the profile has a stat or the rating, else 0.</param>
/// <param name="Normalization">percentile (default), minmax, zscore or cap.</param>
/// <param name="Caps">For cap: the value that scores the full mark, per profile key (attributes default to 20, rating to 8; a metric with none is normalised by percentile).</param>
/// <param name="Floors">For cap: the value that scores zero, per profile key (default 0; rating 5): the component is (x - floor) / (cap - floor), 0 to 1.</param>
/// <param name="Invert">Keys where less is better though the catalogue doesn't say so (for every normalization); the ones it flips already stay flipped once.</param>
/// <param name="Limit">Most players listed when the whole pool is scored (1-200, default 50).</param>
/// <param name="ScanLimit">For the search pool: how many of its results to rank before the best 200 are read (1-5000, default 2000).</param>
/// <param name="Refresh">For the league pool: read the clubs again even if they were read on this game date.</param>
/// <param name="Format">json (default), table or csv.</param>
/// <param name="Columns">For table and csv: the keys to write, as for get_scouted_players plus score, rank, coverage.</param>
/// <param name="ReadLimit">For the search pool: how many of the ranked results are read in full, 1-200 (default 200).</param>
/// <param name="Derived">
/// Metrics the caller defines: {name: {catalogue metric: weight}}, a weighted sum (weights may be negative) usable by its name as a profile key,
/// in a sum, in caps/floors/invert and as a column. The weights are the caller's: the server holds no index.
/// </param>
/// <param name="Ratios">
/// Metrics the caller defines as a ratio: {name: "numerator/denominator"} or "numerator/denominator*scale", each side a catalogue metric, a price metric
/// (valueMin, valueMax, valueMid, wageAmount) or a derived metric. Usable like a derived one (profile key, caps, invert, column, percentile). The
/// operation is the server's, the metrics are the caller's: no weights.
/// </param>
/// <param name="Squad">For the squad pool: which squad of the user's club to score (key, id or name, as for get_squad); the first team when null. Players are normalised among that squad's own.</param>
/// <param name="MaxValue">Leave out of the pool players whose value (the middle of the game's range, valueMid) is above this; players with no value read stay.</param>
/// <param name="MaxWage">Leave out of the pool players whose wage (wageAmount, raw GBP per week) is above this; players with no wage read stay.</param>
/// <param name="ColumnPercentiles">For table and csv: after each column that is a metric, sum, derived metric, attribute or the rating, a "&lt;key&gt;.pct" column with his percentile (0-100, higher always better) among the pool's scored players.</param>
public sealed record FunctionScoresQuery(
    IReadOnlyDictionary<string, double> Profile,
    IReadOnlyList<int>? Players = null,
    string? Pool = null,
    string? Competition = null,
    string? PositionGroup = null,
    int? MinMinutes = null,
    string? Normalization = null,
    IReadOnlyDictionary<string, double>? Caps = null,
    IReadOnlyDictionary<string, double>? Floors = null,
    IReadOnlyList<string>? Invert = null,
    int? Limit = null,
    int? ScanLimit = null,
    bool Refresh = false,
    string? Format = null,
    IReadOnlyList<string>? Columns = null,
    int? ReadLimit = null,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>>? Derived = null,
    bool ColumnPercentiles = false,
    IReadOnlyDictionary<string, string>? Ratios = null,
    double? MaxValue = null,
    double? MaxWage = null,
    string? Squad = null);

// The score of a player is the sum of weight x normalised value over the profile's components that have a value, divided by the
// weights that were present, times 100: a component he has no number for is left out and the rest renormalised (never a zero),
// and coverage says how much of the weight was there. Each value is normalised against the pool's players with the minutes: his
// share of them he beats (percentile), his place between the pool's lowest and highest (minmax), the normal cumulative of his
// z-score (zscore) or his value between a floor and a ceiling the caller gave (cap); where less is better the value is flipped first.
internal sealed class FunctionScoresService(IPeerPoolReader peerPools, ISquadService squadService, IScoutingService scoutingService) : IFunctionScoresService
{
    public const int MaxProfile = 40;
    public const int MaxPlayers = 200;

    /// <summary>Most metrics a request can define, and most metrics in one.</summary>
    public const int MaxDerived = 20;
    public const int MaxDerivedParts = 30;

    /// <summary>Most ids of the players pool: each can cost a search typed into the game's search box.</summary>
    public const int MaxPoolPlayers = 20;
    public const int DefaultLimit = 50;
    public const int DefaultMinMinutes = PercentilesService.DefaultMinMinutes;
    public const double DefaultAttributeCap = 20;
    public const double DefaultRatingFloor = 5;
    public const double DefaultRatingCap = 8;

    /// <summary>Under this many values of a metric in the pool, nothing can be normalised against it.</summary>
    public const int MinValues = 2;

    private const double Tolerance = 1e-9;
    private const string RatingKey = "rating";
    private const char SumSeparator = '+';

    private enum PoolKind { League, Search, Shortlist, Recommendations, Squad, Players }

    private enum Mode { Percentile, MinMax, ZScore, Cap }

    private sealed record Entry(
        string Key, string Kind, double Weight, List<MetricSpec>? Metrics, string? Attribute, bool LowerIsBetter, double? Cap, double Floor = 0);

    private sealed record Checked(
        List<Entry> Entries, PoolKind Pool, Mode Mode, PositionGroup? Group, int MinMinutes, int Limit, OutputFormat Format,
        List<PlayerColumn>? Columns, List<int>? Players, bool ColumnPercentiles, HashSet<string> Inverted, double? MaxValue = null, double? MaxWage = null);

    private sealed record Loaded(
        List<ScorePlayer> Players, PeerPool Context, string? Competition, string? Date, List<string> Warnings);

    public async Task<Result<FunctionScoreReport>> GetScoresAsync(FunctionScoresQuery query, CancellationToken cancellationToken = default)
    {
        var parsed = Check(query);

        if (parsed.IsFailed)
        {
            return parsed.ToResult<FunctionScoreReport>();
        }

        var request = parsed.Value;
        var loaded = await LoadAsync(query, request, cancellationToken);

        if (loaded.IsFailed)
        {
            return loaded.ToResult<FunctionScoreReport>();
        }

        return Result.Ok(Score(request, loaded.Value));
    }

    // ---- the query

    private static Result<Checked> Check(FunctionScoresQuery query)
    {
        var errors = new List<ValidationError>();

        var mode = ParseMode(query.Normalization, errors);
        var pool = ParsePool(query.Pool, errors);
        PositionGroup? group = null;
        var derived = ReadDerived(query.Derived, errors);
        ReadRatios(query.Ratios, derived, errors);
        var inverted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var looseInverts = new List<(string Given, string Key)>();
        var entries = ReadProfile(query, mode, derived, inverted, looseInverts, errors);

        if (query.PositionGroup is { } text)
        {
            if (Enum.GetValues<PositionGroup>().Select(g => (PositionGroup?)g).FirstOrDefault(g => g.ToString()!.Equals(text.Trim(), StringComparison.OrdinalIgnoreCase)) is { } found)
            {
                group = found;
            }
            else
            {
                errors.Add(new ValidationError("positionGroup", [$"'{text}' isn't a position group. Use any of: {string.Join(", ", Enum.GetValues<PositionGroup>())}."]));
            }
        }

        var ids = query.Players is { Count: > 0 } given ? given.ToList() : null;

        if (ids is not null && (ids.Count > MaxPlayers || ids.Any(id => id <= 0) || ids.Distinct().Count() != ids.Count))
        {
            errors.Add(new ValidationError("players", [$"Give at most {MaxPlayers} different FM player ids."]));
        }

        if (pool == PoolKind.Players && ids is null)
        {
            errors.Add(new ValidationError("players", ["The players pool is the players given: give their ids."]));
        }
        else if (pool == PoolKind.Players && ids!.Count > MaxPoolPlayers)
        {
            errors.Add(new ValidationError("players", [$"The players pool takes at most {MaxPoolPlayers} ids (each can need a search in the game). For more, use the squad, a list or a league."]));
        }

        // Team context (the player's own club's squad) only exists where whole squads are read.
        if (pool is PoolKind.Search or PoolKind.Shortlist or PoolKind.Recommendations)
        {
            var needTeam = entries.SelectMany(e => e.Metrics ?? []).SelectMany(PercentileMetrics.Leaves)
                .Concat(derived.Values.SelectMany(PercentileMetrics.Leaves))
                .Where(m => PercentileMetrics.TeamContextNames.Contains(m.Key)).Select(m => m.Key).Distinct().ToList();

            if (needTeam.Count > 0)
            {
                errors.Add(new ValidationError(
                    "profile", [$"{string.Join(", ", needTeam)} need the player's whole team as context, which only the league, players and squad pools read."]));
            }
        }

        if (query.Competition is not null && pool != PoolKind.League)
        {
            errors.Add(new ValidationError("competition", ["A competition goes with the league pool."]));
        }

        if (!string.IsNullOrWhiteSpace(query.Squad) && pool != PoolKind.Squad)
        {
            errors.Add(new ValidationError("squad", ["A squad goes with the squad pool: set pool to squad to score a squad of the club."]));
        }

        if (query.ScanLimit is not null && pool != PoolKind.Search)
        {
            errors.Add(new ValidationError("scanLimit", ["scanLimit goes with the search pool."]));
        }

        if (query.ReadLimit is not null && pool != PoolKind.Search)
        {
            errors.Add(new ValidationError("readLimit", ["readLimit goes with the search pool."]));
        }

        if (query.ReadLimit is < 1 or > ScoutingService.MaxLimit)
        {
            errors.Add(new ValidationError("readLimit", [$"The read limit runs 1 to {ScoutingService.MaxLimit}."]));
        }

        if (query.ScanLimit is < 1 or > ScoutingService.MaxScanLimit)
        {
            errors.Add(new ValidationError("scanLimit", [$"The scan limit runs 1 to {ScoutingService.MaxScanLimit}."]));
        }

        var usesStats = entries.Any(e => e.Kind != "attribute");
        var minutes = query.MinMinutes ?? (usesStats ? DefaultMinMinutes : 0);

        if (minutes is < 0 or > PercentilesService.MaxMinMinutes)
        {
            errors.Add(new ValidationError("minMinutes", [$"minMinutes runs from 0 to {PercentilesService.MaxMinMinutes}."]));
        }

        if (query.MaxValue is < 0 || query.MaxValue is { } v && !double.IsFinite(v))
        {
            errors.Add(new ValidationError("maxValue", ["maxValue is an amount of 0 or more."]));
        }

        if (query.MaxWage is < 0 || query.MaxWage is { } w && !double.IsFinite(w))
        {
            errors.Add(new ValidationError("maxWage", ["maxWage is an amount of 0 or more."]));
        }

        var limit = query.Limit ?? DefaultLimit;

        if (limit is < 1 or > MaxPlayers)
        {
            errors.Add(new ValidationError("limit", [$"The limit runs 1 to {MaxPlayers}."]));
        }

        var format = OutputFormats.Parse(query.Format);
        List<PlayerColumn>? columns = null;

        if (format.IsFailed)
        {
            errors.AddRange(format.Errors.OfType<ValidationError>());
        }
        else if (format.Value == OutputFormat.Json)
        {
            if (query.Columns is { Count: > 0 })
            {
                errors.Add(new ValidationError("columns", ["columns goes with format table or csv."]));
            }

            if (query.ColumnPercentiles)
            {
                errors.Add(new ValidationError("columnPercentiles", ["columnPercentiles goes with format table or csv."]));
            }
        }
        else
        {
            var resolved = PlayerColumns.Resolve(
                query.Columns is { Count: > 0 } ? query.Columns : DefaultColumns(entries), withScores: true,
                teamContext: pool is not (PoolKind.Search or PoolKind.Shortlist or PoolKind.Recommendations), derived: derived);

            if (resolved.IsFailed)
            {
                errors.AddRange(resolved.Errors.OfType<ValidationError>());
            }
            else
            {
                columns = resolved.Value;
            }
        }

        // An inverted key outside the profile only means something for the percentile of a column of the table.
        foreach (var (asked, key) in looseInverts)
        {
            if (!query.ColumnPercentiles || columns is null || !columns.Any(c => c.Key.Equals(key, StringComparison.OrdinalIgnoreCase)))
            {
                errors.Add(new ValidationError("profile", [$"invert {asked}: not in the profile" + (query.ColumnPercentiles ? " or the columns." : " (with columnPercentiles it can be a column).")]));
            }
        }

        return errors.Count > 0
            ? Result.Fail<Checked>(errors)
            : Result.Ok(new Checked(entries, pool, mode, group, minutes, limit, format.Value, columns, ids, query.ColumnPercentiles, inverted, query.MaxValue, query.MaxWage));
    }

    private static List<string> DefaultColumns(List<Entry> entries)
    {
        return ["rank", "name", "age", "club", "minutes", "score", .. entries.Select(e => e.Key)];
    }

    private static Mode ParseMode(string? text, List<ValidationError> errors)
    {
        switch ((text ?? "percentile").Trim().ToLowerInvariant())
        {
            case "percentile":
                return Mode.Percentile;
            case "minmax":
                return Mode.MinMax;
            case "zscore":
                return Mode.ZScore;
            case "cap":
                return Mode.Cap;
            default:
                errors.Add(new ValidationError("normalization", [$"'{text}' isn't a normalization. Use percentile, minmax, zscore or cap."]));
                return Mode.Percentile;
        }
    }

    private static PoolKind ParsePool(string? text, List<ValidationError> errors)
    {
        var name = (text ?? "league").Trim();

        if (Enum.GetValues<PoolKind>().Select(k => (PoolKind?)k).FirstOrDefault(k => k.ToString()!.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } kind)
        {
            return kind;
        }

        errors.Add(new ValidationError("pool", [$"'{text}' isn't a pool. Use {string.Join(", ", Enum.GetNames<PoolKind>().Select(n => n.ToLowerInvariant()))}."]));
        return PoolKind.League;
    }

    // The budget cuts: a known value or wage above the cap leaves the pool; one the game didn't give stays (the answer can't say he's dear).
    private static double? Price(string metric, ScorePlayer player)
    {
        return PercentileMetrics.Resolve(metric)!.Value(player.Peer, null!);
    }

    private static bool WithinBudget(ScorePlayer player, Checked request)
    {
        var value = Price(PercentileMetrics.ValueMid, player);
        var wage = Price(PercentileMetrics.WageAmount, player);

        return (request.MaxValue is not { } maxValue || value is not { } v || v <= maxValue) && (request.MaxWage is not { } maxWage || wage is not { } w || w <= maxWage);
    }

    private static readonly System.Text.RegularExpressions.Regex RatioPattern = new(
        @"^\s*(?<a>[^/*]+?)\s*/\s*(?<b>[^/*]+?)\s*(?:\*\s*(?<k>[-+]?\d+(?:\.\d+)?(?:[eE][-+]?\d+)?))?\s*$",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    // The ratios the caller defined: {name: "a/b"} or "a/b*scale", each side a catalogue metric, a price metric or a derived metric. A side naming another ratio
    // is read only if that ratio comes earlier in the dictionary (the caller's order); otherwise it is an unknown metric. Prefer derived for chains.
    private static void ReadRatios(IReadOnlyDictionary<string, string>? given, Dictionary<string, MetricSpec> derived, List<ValidationError> errors)
    {
        var problems = new List<string>();

        if (given is { Count: > MaxDerived })
        {
            problems.Add($"Define at most {MaxDerived} ratios.");
            given = null;
        }

        foreach (var (name, expression) in given ?? new Dictionary<string, string>())
        {
            var key = name.Trim();

            if (key.Length == 0 || !char.IsLetter(key[0]) || !key.All(c => char.IsLetterOrDigit(c) || c == '_'))
            {
                problems.Add($"{name}: a ratio name starts with a letter and has only letters, digits and '_'.");
                continue;
            }

            if (PlayerColumns.IsReserved(key) || PercentileMetrics.Resolve(key) is not null || PlayerStatKeys.Resolve(key) is not null || derived.ContainsKey(key))
            {
                problems.Add($"{name}: that name is already a column, stat, composite, derived metric or the rating; choose another.");
                continue;
            }

            var match = RatioPattern.Match(expression ?? string.Empty);

            if (!match.Success)
            {
                problems.Add($"{name}: '{expression}' isn't 'numerator/denominator' (optionally '*scale').");
                continue;
            }

            var scale = match.Groups["k"].Success ? double.Parse(match.Groups["k"].Value, CultureInfo.InvariantCulture) : 1;
            var sides = new[] { match.Groups["a"].Value.Trim(), match.Groups["b"].Value.Trim() }
                .Select(side => derived.TryGetValue(side, out var defined) ? defined : side.Equals(RatingKey, StringComparison.OrdinalIgnoreCase) ? PercentileMetrics.Rating() : PercentileMetrics.Resolve(side)).ToList();

            if (sides.Any(side => side is null) || !double.IsFinite(scale) || scale <= 0)
            {
                problems.Add($"{name}: '{expression}' needs two metrics (a catalogue stat or composite, valueMin / valueMax / valueMid / wageAmount, a derived metric, or rating) and a scale above 0 (a negative one would reverse the direction).");
                continue;
            }

            derived[key] = PercentileMetrics.Ratio(key, sides[0]!, sides[1]!, scale);
        }

        if (problems.Count > 0)
        {
            errors.Add(new ValidationError("ratios", problems));
        }
    }

    // The metrics the caller defined: {name: {metric: weight}} as metrics of their own. A name is free (letters, digits and _, not a
    // metric, stat, column or score of the catalogue), a part is a metric of the catalogue with a weight that isn't zero.
    private static Dictionary<string, MetricSpec> ReadDerived(IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>>? given, List<ValidationError> errors)
    {
        var derived = new Dictionary<string, MetricSpec>(StringComparer.OrdinalIgnoreCase);
        var problems = new List<string>();

        if (given is { Count: > MaxDerived })
        {
            problems.Add($"Define at most {MaxDerived} metrics.");
            given = null;
        }

        foreach (var (name, weights) in given ?? new Dictionary<string, IReadOnlyDictionary<string, double>>())
        {
            var key = name.Trim();

            if (key.Length == 0 || !char.IsLetter(key[0]) || !key.All(c => char.IsLetterOrDigit(c) || c == '_'))
            {
                problems.Add($"{name}: a derived name starts with a letter and has only letters, digits and '_'.");
                continue;
            }

            if (PlayerColumns.IsReserved(key) || PercentileMetrics.Resolve(key) is not null || PlayerStatKeys.Resolve(key) is not null)
            {
                problems.Add($"{name}: that name is already a column, stat, composite or the rating; choose another.");
                continue;
            }

            if (derived.ContainsKey(key))
            {
                problems.Add($"{name}: defined twice.");
                continue;
            }

            if (weights.Count == 0 || weights.Count > MaxDerivedParts)
            {
                problems.Add($"{name}: give 1 to {MaxDerivedParts} metrics with their weights.");
                continue;
            }

            var parts = new List<(MetricSpec Metric, double Weight)>();
            var bad = false;

            foreach (var (part, weight) in weights)
            {
                if (!double.IsFinite(weight) || weight == 0)
                {
                    problems.Add($"{name}: the weight of {part} must be a number other than 0.");
                    bad = true;
                }
                else if (PercentileMetrics.Resolve(part) is not { } metric)
                {
                    problems.Add(
                        PercentileMetrics.IsTotal(part)
                            ? $"{name}: '{part}' is a season total or a usage number; use its per-90 form."
                            : $"{name}: '{part}' is not a metric of the catalogue (a stat key or a composite).");
                    bad = true;
                }
                else if (parts.Any(p => p.Metric.Key == metric.Key))
                {
                    problems.Add($"{name}: '{part}' twice.");
                    bad = true;
                }
                else
                {
                    parts.Add((metric, weight));
                }
            }

            if (!bad)
            {
                derived[key] = PercentileMetrics.Derived(key, parts);
            }
        }

        if (problems.Count > 0)
        {
            errors.Add(new ValidationError("derived", problems));
        }

        return derived;
    }

    private static List<Entry> ReadProfile(
        FunctionScoresQuery query, Mode mode, Dictionary<string, MetricSpec> derived, HashSet<string> inverted,
        List<(string Given, string Key)> looseInverts, List<ValidationError> errors)
    {
        var entries = new List<Entry>();
        var problems = new List<string>();

        if (query.Profile.Count == 0 || query.Profile.Count > MaxProfile)
        {
            errors.Add(new ValidationError("profile", [$"Give 1 to {MaxProfile} components with their weights, e.g. {{\"tacklesCompletedPer90\": 2, \"interceptionsPer90+blocksPer90\": 1, \"attr.Passing\": 1, \"rating\": 1}}."]));
            return entries;
        }

        if (mode != Mode.Cap)
        {
            if (query.Caps is { Count: > 0 })
            {
                errors.Add(new ValidationError("caps", ["caps goes with normalization cap."]));
            }

            if (query.Floors is { Count: > 0 })
            {
                errors.Add(new ValidationError("floors", ["floors goes with normalization cap."]));
            }
        }

        foreach (var (key, weight) in query.Profile)
        {
            if (!double.IsFinite(weight) || weight <= 0)
            {
                problems.Add($"{key}: the weight must be a number above 0 (got {weight.ToString(CultureInfo.InvariantCulture)}).");
                continue;
            }

            var entry = ResolveKey(key, weight, derived, out var problem);

            if (entry is null)
            {
                problems.Add(problem!);
            }
            else if (entries.Any(e => e.Key.Equals(entry.Key, StringComparison.OrdinalIgnoreCase)))
            {
                problems.Add($"{key}: the same component as another key ({entry.Key}).");
            }
            else
            {
                entries.Add(entry);
            }
        }

        // Where less is better though the catalogue doesn't say so: flipped for every normalization, once.
        foreach (var key in query.Invert ?? [])
        {
            var named = ResolveKey(key, 1, derived, out var problem);
            var index = named is null ? -1 : entries.FindIndex(e => e.Key == named.Key);

            if (named is null)
            {
                problems.Add($"invert {problem}");
            }
            else if (index < 0)
            {
                // Not a component: it may be a column whose percentile is flipped, which the columns decide.
                looseInverts.Add((key, named.Key));
                inverted.Add(named.Key);
            }
            else
            {
                entries[index] = entries[index] with { LowerIsBetter = true };
                inverted.Add(named.Key);
            }
        }

        if (mode == Mode.Cap)
        {
            var caps = Named(query.Caps, "caps", entries, derived, problems);
            var floors = Named(query.Floors, "floors", entries, derived, problems);

            for (var i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                double? cap = caps.TryGetValue(entry.Key, out var givenCap)
                    ? givenCap
                    : entry.Kind == "attribute" ? DefaultAttributeCap : entry.Kind == "rating" ? DefaultRatingCap : null;
                var floor = floors.TryGetValue(entry.Key, out var givenFloor) ? givenFloor : entry.Kind == "rating" ? DefaultRatingFloor : 0;

                if (cap is null && floors.ContainsKey(entry.Key))
                {
                    problems.Add($"floors: {entry.Key} has a floor but no ceiling.");
                }
                else if (cap <= floor)
                {
                    problems.Add($"{entry.Key}: the ceiling ({cap.Value.ToString(CultureInfo.InvariantCulture)}) must be above the floor ({floor.ToString(CultureInfo.InvariantCulture)}).");
                }

                entries[i] = entry with { Cap = cap, Floor = floor };
            }
        }

        if (problems.Count > 0)
        {
            errors.Add(new ValidationError("profile", problems));
        }

        return entries;
    }

    // The numbers per profile key (caps, floors), by the key's canonical name.
    private static Dictionary<string, double> Named(
        IReadOnlyDictionary<string, double>? given, string what, List<Entry> entries, Dictionary<string, MetricSpec> derived, List<string> problems)
    {
        var named = new Dictionary<string, double>();

        foreach (var (key, number) in given ?? new Dictionary<string, double>())
        {
            var entry = ResolveKey(key, 1, derived, out var problem);

            if (entry is null)
            {
                problems.Add($"{what} {problem}");
            }
            else if (!entries.Any(e => e.Key == entry.Key))
            {
                problems.Add($"{what} {key}: not in the profile.");
            }
            else if (!double.IsFinite(number) || (what == "caps" && number <= 0))
            {
                problems.Add($"{what} {key}: not a valid number{(what == "caps" ? " above 0" : string.Empty)}.");
            }
            else
            {
                named[entry.Key] = number;
            }
        }

        return named;
    }

    private static Entry? ResolveKey(string key, double weight, Dictionary<string, MetricSpec> derived, out string? problem)
    {
        var name = key.Trim();
        problem = null;

        if (name.Equals(RatingKey, StringComparison.OrdinalIgnoreCase))
        {
            return new Entry(RatingKey, "rating", weight, null, null, false, null);
        }

        if (name.StartsWith(PlayerColumns.AttributePrefix, StringComparison.OrdinalIgnoreCase))
        {
            var attribute = name[PlayerColumns.AttributePrefix.Length..].Trim();

            if (PlayerAttributes.Visible.FirstOrDefault(a => a.Name.Equals(attribute, StringComparison.OrdinalIgnoreCase)) is { } found)
            {
                return new Entry(PlayerColumns.AttributePrefix + found.Name, "attribute", weight, null, found.Name, false, null);
            }

            problem = PlayerAttributes.Hidden.Any(a => a.Name.Equals(attribute, StringComparison.OrdinalIgnoreCase))
                ? $"{key}: a hidden attribute isn't scored."
                : $"{key}: not an attribute. Use attr.<Name> with one of: {string.Join(", ", PlayerAttributes.Visible.Select(a => a.Name))}.";
            return null;
        }

        // A sum of metrics is one component with one ceiling ("interceptionsPer90+blocksPer90"); a player needs every part.
        var parts = name.Split(SumSeparator, StringSplitOptions.TrimEntries);
        var metrics = new List<MetricSpec>();

        foreach (var part in parts)
        {
            if ((derived.TryGetValue(part, out var defined) ? defined : PercentileMetrics.Resolve(part)) is { } metric)
            {
                metrics.Add(metric);
                continue;
            }

            problem = PercentileMetrics.IsTotal(part)
                ? $"{key}: '{part}' is a season total or a usage number, which grows with the minutes played; use its per-90 form."
                : $"{key}: '{part}' is not a metric. Use a stat key such as 'pressuresCompletedPer90' or 'defending.interceptionsPer90', a composite " +
                  $"({string.Join(", ", PercentileMetrics.CompositeNames)}), a metric you define in derived, a sum 'a+b' of them, 'attr.<Attribute>' or 'rating'.";
            return null;
        }

        if (metrics.DistinctBy(m => m.Key).Count() != metrics.Count)
        {
            problem = $"{key}: a metric twice in a sum.";
            return null;
        }

        // A sum is flipped when every part is "less is better"; a mix has no direction (flip one part by naming it alone).
        var lower = metrics.Count(m => m.LowerIsBetter);

        if (lower > 0 && lower < metrics.Count)
        {
            problem = $"{key}: the sum mixes metrics where less is better ({string.Join(", ", metrics.Where(m => m.LowerIsBetter).Select(m => m.Key))}) " +
                      "with ones where more is: score them as separate components.";
            return null;
        }

        return new Entry(string.Join(SumSeparator, metrics.Select(m => m.Key)), "metric", weight, metrics, null, lower == metrics.Count, null);
    }

    // ---- the pool

    private async Task<Result<Loaded>> LoadAsync(FunctionScoresQuery query, Checked request, CancellationToken cancellationToken)
    {
        try
        {
            switch (request.Pool)
            {
                case PoolKind.League:
                    {
                        var read = await peerPools.ReadCompetitionAsync(query.Competition, query.Refresh, cancellationToken);

                        return read.IsFailed
                            ? read.ToResult<Loaded>()
                            : Result.Ok(new Loaded(
                                read.Value.Pool.Players.Select(ScorePlayer.From).ToList(), read.Value.Pool, read.Value.Competition, Day(read.Value.Date), read.Value.Warnings));
                    }

                case PoolKind.Players:
                    {
                        var read = await peerPools.ReadLeaguesOfAsync(request.Players!, query.Refresh, cancellationToken);

                        if (read.IsFailed)
                        {
                            return read.ToResult<Loaded>();
                        }

                        var wanted = request.Players!.ToHashSet();
                        var found = read.Value.Pool.Players.Where(p => wanted.Contains(p.Id)).Select(ScorePlayer.From).ToList();
                        return Result.Ok(new Loaded(found, read.Value.Pool, read.Value.Competition, Day(read.Value.Date), read.Value.Warnings));
                    }

                case PoolKind.Squad:
                    return await LoadSquadAsync(request, query.Squad, cancellationToken);

                default:
                    return await LoadScoutedAsync(query, request, cancellationToken);
            }
        }
        catch (GameUnavailableException exception)
        {
            return Result.Fail<Loaded>(new GameUnavailableError(exception.Message));
        }
    }

    private static string? Day(DateOnly? date)
    {
        return date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private static (List<string> Groups, bool Attributes, bool Contract) Needs(Checked request)
    {
        var groups = request.Entries.Where(e => e.Metrics is not null).SelectMany(e => e.Metrics!).SelectMany(PlayerColumns.GroupsOf)
            .Concat(request.Columns?.SelectMany(c => c.Groups) ?? [])
            .Distinct().Select(g => g.ToString().ToLowerInvariant()).ToList();

        return (
            groups,
            request.Entries.Any(e => e.Kind == "attribute") || (request.Columns?.Any(c => c.NeedsAttributes) ?? false),
            (request.Columns?.Any(c => c.NeedsContract) ?? false) || request.MaxValue is not null || request.MaxWage is not null
            || request.Entries.Any(e => e.Metrics?.Any(PercentileMetrics.ReadsPrice) == true));
    }

    private async Task<Result<Loaded>> LoadSquadAsync(Checked request, string? squadName, CancellationToken cancellationToken)
    {
        var (groups, attributes, contract) = Needs(request);

        // The minutes only come with a stat group: a profile of ratings and attributes still needs them.
        if (groups.Count == 0)
        {
            groups.Add(PlayerStatGroup.Shooting.ToString().ToLowerInvariant());
        }

        var squad = await squadService.GetSquadAsync(
            includeAttributes: attributes, includeStats: true, statGroups: groups, includeContracts: contract, squad: squadName, cancellationToken: cancellationToken);

        if (squad.IsFailed)
        {
            return squad.ToResult<Loaded>();
        }

        var players = squad.Value.Players.Select(p => ScorePlayer.From(p, 0, squad.Value.TeamName)).ToList();
        var context = new PeerPool(squad.Value.TeamName, null, 1, players.Select(p => p.Peer).ToList());
        return Result.Ok(new Loaded(players, context, squad.Value.TeamName, null, [.. squad.Value.Warnings ?? []]));
    }

    private async Task<Result<Loaded>> LoadScoutedAsync(FunctionScoresQuery query, Checked request, CancellationToken cancellationToken)
    {
        var (groups, attributes, _) = Needs(request);
        var source = request.Pool switch
        {
            PoolKind.Search => ScoutingSource.Search,
            PoolKind.Shortlist => ScoutingSource.Shortlist,
            _ => ScoutingSource.Recommendations
        };

        // Each player's usage (the minutes) only comes with a stat group.
        if (groups.Count == 0)
        {
            groups.Add(PlayerStatGroup.Shooting.ToString().ToLowerInvariant());
        }

        // The search holds thousands: its first scanLimit results are ranked (best graded over the minutes), and the best readLimit (200) are read.
        var search = source == ScoutingSource.Search;
        var list = await scoutingService.GetPlayersAsync(
            source, includeAttributes: attributes, limit: search ? query.ReadLimit ?? ScoutingService.MaxLimit : null, statGroups: groups,
            minMinutes: search ? request.MinMinutes : null, scanLimit: search ? query.ScanLimit : null, cancellationToken: cancellationToken);

        if (list.IsFailed)
        {
            return list.ToResult<Loaded>();
        }

        var warnings = new List<string>(list.Value.Warnings ?? []);

        if (list.Value.Total > list.Value.Players.Count)
        {
            warnings.Add(
                $"The pool holds {list.Value.Players.Count} of the {list.Value.Total} players the {request.Pool.ToString().ToLowerInvariant()} lists" +
                (list.Value.Scanned is { } scanned ? $" (the best graded of its first {scanned} results with the minutes)" : string.Empty) +
                ": normalised against them only.");
        }

        var players = list.Value.Players.Select(ScorePlayer.From).ToList();

        // Free agents and players who haven't played come with no minutes (and no club), in any of the scouting pools (search, shortlist,
        // recommendations): the stat components leave them out (no value, lower coverage); attribute components still score them (an unplayed player has no rating either).
        var unplayed = players.Count(p => p.Minutes <= 0);

        if (unplayed > 0)
        {
            warnings.Add(
                $"{unplayed} of the {players.Count} players read have no minutes this season (no club, or yet to play), so no stats: " +
                $"{(request.MinMinutes > 0 ? "the minutes cut-off leaves them out" : "they are left out of the stat-based components (no value, lower coverage; only attribute components score them, there is no rating either); ask for a minMinutes to leave them out of the pool")}.");
        }

        var context = new PeerPool("scouting", null, 0, [], [], [], []);
        return Result.Ok(new Loaded(players, context, null, null, warnings));
    }

    // ---- the scores

    private sealed class Distribution
    {
        public Distribution(List<double> values)
        {
            Values = values;
            Min = values.Count == 0 ? 0 : values.Min();
            Max = values.Count == 0 ? 0 : values.Max();
            Mean = values.Count == 0 ? 0 : values.Average();
            Std = values.Count == 0 ? 0 : Math.Sqrt(values.Sum(v => (v - Mean) * (v - Mean)) / values.Count);
        }

        public List<double> Values { get; }
        public double Min { get; }
        public double Max { get; }
        public double Mean { get; }
        public double Std { get; }
        public bool AllEqual => Max - Min <= Tolerance;
    }

    private static FunctionScoreReport Score(Checked request, Loaded loaded)
    {
        var report = new FunctionScoreReport
        {
            Pool = request.Pool.ToString().ToLowerInvariant(),
            Competition = loaded.Competition,
            Date = loaded.Date,
            Normalization = request.Mode.ToString().ToLowerInvariant(),
            MinMinutes = request.MinMinutes,
            PoolRead = loaded.Players.Count,
            PositionGroup = request.Group?.ToString(),
            Profile = request.Entries.Select(e => new FunctionScoreProfileEntry
            {
                Key = e.Key,
                Kind = e.Kind,
                Weight = e.Weight,
                LowerIsBetter = e.LowerIsBetter,
                Cap = e.Cap,
                Floor = request.Mode == Mode.Cap ? e.Floor : null
            }).ToList()
        };

        report.Warnings.AddRange(loaded.Warnings);

        if (PercentileMetrics.AsksForAllanEffort(request.Entries.SelectMany(e => e.Metrics ?? []))
            || request.Columns?.Any(c => c.Key == PercentileMetrics.AllanEffortScore) == true)
        {
            report.Warnings.Add(PercentileMetrics.AllanEffortWarning);
        }

        bool Eligible(ScorePlayer p) => p.Minutes >= request.MinMinutes && (request.Group is not { } g || p.Peer.Groups.Contains(g)) && WithinBudget(p, request);

        var population = loaded.Players.Where(Eligible).ToList();
        report.PoolSize = population.Count;

        if (request.MaxValue is not null || request.MaxWage is not null)
        {
            var kept = population.Count(p => (request.MaxValue is not null && Price(PercentileMetrics.ValueMid, p) is null) || (request.MaxWage is not null && Price(PercentileMetrics.WageAmount, p) is null));

            if (kept > 0)
            {
                report.Warnings.Add($"{kept} player(s) in the pool have no value/wage read and were kept despite maxValue/maxWage: check their price by hand.");
            }
        }

        var distributions = request.Entries.ToDictionary(
            e => e.Key,
            e => new Distribution(population.Select(p => Raw(e, p, loaded.Context)?.Value).OfType<double>().ToList()));

        if (request.Mode == Mode.Cap && request.Entries.Where(e => e.Cap is null).Select(e => e.Key).ToList() is { Count: > 0 } uncapped)
        {
            report.Warnings.Add($"No ceiling for {string.Join(", ", uncapped)}: those are normalised by percentile against the pool.");
        }

        if (request.Mode != Mode.Cap || HasUncapped(request))
        {
            if (population.Count is > 0 and < MinValues)
            {
                var noScore = request.Entries.All(e => request.Mode != Mode.Cap || e.Cap is null);
                report.Warnings.Add(
                    $"Only {population.Count} player in the pool: {report.Normalization} has nothing to normalise against, so " +
                    (noScore ? "he gets no score. " : "the components without a cap are left out of his score. ") +
                    "Add players, or use normalization 'cap' (with caps) to score him on his own.");
            }
            else if (population.Count > 0 && population.Count < PercentilesService.MinPeers)
            {
                report.Warnings.Add($"Only {population.Count} player(s) in the pool: {report.Normalization} values are rough.");
            }

            foreach (var entry in request.Entries.Where(e => request.Mode != Mode.Cap || e.Cap is null))
            {
                if (distributions[entry.Key] is { Values.Count: >= MinValues, AllEqual: true })
                {
                    report.Warnings.Add($"{entry.Key}: every player of the pool has the same value, so it doesn't tell them apart (it counts as the middle, 0.5).");
                }
            }
        }

        if (request.Pool is PoolKind.League or PoolKind.Players && request.Entries.Any(e => e.Kind == "attribute"))
        {
            report.Warnings.Add(
                "The game gives attributes only for the user's squad and the scouting lists: players of other clubs have none, so attr.* " +
                "components are missing for them. Use the squad, shortlist, recommendations or search pool for attributes.");
        }

        var candidates = new List<(ScorePlayer Player, string? Excluded)>();

        if (request.Players is { } ids)
        {
            foreach (var id in ids)
            {
                if (loaded.Players.FirstOrDefault(p => p.Id == id) is not { } player)
                {
                    report.NotFound.Add(id);
                }
                else
                {
                    candidates.Add((player, Eligible(player) ? null : ExcludedReason(player, request)));
                }
            }

            if (report.NotFound.Count > 0)
            {
                report.Warnings.Add(
                    $"Not in the pool: {string.Join(", ", report.NotFound)}. " + request.Pool switch
                    {
                        PoolKind.League => "The league pool holds the players of the competition's clubs: ask for another competition or pool players.",
                        PoolKind.Players => PlayersNotFoundReason(report.Warnings, report.NotFound),
                        PoolKind.Squad => "Only the user's own players are in the squad pool.",
                        _ => "The list doesn't hold him (for the search: not among its first results read)."
                    });
            }
        }
        else
        {
            candidates.AddRange(population.Select(p => (p, (string?)null)));
        }

        var scored = candidates.Select(c => ScorePlayerOf(c.Player, c.Excluded, request, distributions, loaded.Context)).ToList();
        RankPlayers(scored);

        var missing = scored.Count(p => p.Score is not null && p.Missing is not null);

        if (missing > 0)
        {
            report.Warnings.Add(
                $"{missing} player(s) lack a value for some components: those don't count as zero, the score is of the weights present " +
                "(see coverage and missing).");
        }

        if (scored.Any(p => p.Estimated == true))
        {
            report.Warnings.Add("Some attributes are the middle of the range the scouting shows (estimated): they narrow as he is scouted.");
        }

        var ordered = scored
            .OrderBy(p => p.Score is null)
            .ThenByDescending(p => p.Score ?? 0)
            .ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        report.Scored = scored.Count(p => p.Score is not null);
        var listed = request.Players is null ? ordered.Take(request.Limit).ToList() : ordered;

        if (listed.Count < ordered.Count && listed.Count(p => p.Score is not null) < report.Scored)
        {
            // Counted as the report's scored total is: players with no score (too few minutes, no value) come after the scored.
            report.Warnings.Add(
                $"{listed.Count(p => p.Score is not null)} of {report.Scored} scored players are listed (limit {request.Limit}); the ranks are over all of them.");
        }

        if (request.Format == OutputFormat.Json)
        {
            report.Players = listed;
        }
        else
        {
            var byId = candidates.ToDictionary(c => c.Player.Id, c => c.Player);
            var tableColumns = request.ColumnPercentiles ? WithPercentiles(request, population, loaded.Context, report.Warnings) : request.Columns!;
            report.Table = PlayerColumns.Build(tableColumns, listed.Select(p => new PlayerRowContext(byId[p.PlayerId], loaded.Context, p)));

            var attributeColumns = request.Columns!.Where(c => c.NeedsAttributes).Select(c => c.Key[PlayerColumns.AttributePrefix.Length..]).ToList();

            if (listed.Any(p => attributeColumns.Any(a => byId[p.PlayerId].Attribute(a)?.Estimated == true)))
            {
                report.Warnings.Add("An attribute column holds the middle of the range for a player still being scouted.");
            }
        }

        return report;
    }

    // After each numeric column its "<key>.pct": where his number stands among the pool's scored players (the ones who made the minutes and
    // the position cut), 0-100 and higher always better, the way the sheets' colour scale and arrows read a column against its rows.
    private static List<PlayerColumn> WithPercentiles(Checked request, List<ScorePlayer> population, PeerPool context, List<string> warnings)
    {
        var columns = new List<PlayerColumn>();
        var thin = false;

        foreach (var column in request.Columns!)
        {
            columns.Add(column);

            if (column.Numeric is not { } numeric)
            {
                continue;
            }

            var values = population.Select(p => numeric(new PlayerRowContext(p, context, null))).OfType<double>().ToList();
            var lower = column.LowerIsBetter || request.Inverted.Contains(column.Key);
            thin |= values.Count < MinValues;

            columns.Add(new PlayerColumn(
                $"{column.Key}.pct",
                row => values.Count >= MinValues && row.Score?.Excluded is null && numeric(row) is { } value ? Math.Round(PercentileMath.Rank(values, value, lower), 1) : null,
                column.Groups, column.NeedsAttributes, column.NeedsContract, column.NeedsUsage));
        }

        if (thin)
        {
            warnings.Add($"A column has fewer than {MinValues} values in the pool, so its percentile column is empty.");
        }

        return columns;
    }

    private static bool HasUncapped(Checked request)
    {
        return request.Entries.Any(e => e.Cap is null);
    }

    // The cause is the one the lookup warned of ("Player N isn't ranked: ..."); only a lookup that said nothing is a league not found.
    private static string PlayersNotFoundReason(List<string> warnings, List<int> notFound)
    {
        return notFound.Any(id => warnings.Any(w => w.StartsWith($"Player {id} isn't ranked:", StringComparison.Ordinal)))
            ? "The cause is in the 'Player N isn't ranked' warning(s) above (a free agent has no league; otherwise the game couldn't answer)."
            : "His league couldn't be found or read (a free agent has none).";
    }

    private static string ExcludedReason(ScorePlayer player, Checked request)
    {
        if (player.Minutes < request.MinMinutes)
        {
            return $"{player.Minutes} minutes this season, under the {request.MinMinutes} asked for.";
        }

        return !WithinBudget(player, request)
            ? "His value or wage is above the maxValue / maxWage asked for."
            : $"He can't play {request.Group} (as far as the game says).";
    }

    private static FunctionScorePlayer ScorePlayerOf(
        ScorePlayer player, string? excluded, Checked request, Dictionary<string, Distribution> distributions, PeerPool context)
    {
        var result = new FunctionScorePlayer
        {
            PlayerId = player.Id,
            Name = player.Name,
            Age = player.Age,
            Club = player.Club,
            Minutes = player.Minutes,
            Excluded = excluded
        };

        if (excluded is not null)
        {
            return result;
        }

        var total = request.Entries.Sum(e => e.Weight);
        double present = 0;
        double sum = 0;

        foreach (var entry in request.Entries)
        {
            var component = new FunctionScoreComponent { Key = entry.Key };
            var raw = Raw(entry, player, context);

            if (raw is null)
            {
                component.Note = "no value for him";
                (result.Missing ??= []).Add(entry.Key);
            }
            else
            {
                component.Raw = Math.Round(raw.Value.Value, 4);
                component.Estimated = raw.Value.Estimated ? true : null;
                result.Estimated = raw.Value.Estimated ? true : result.Estimated;

                var (normalized, z, note) = Normalize(entry, raw.Value.Value, distributions[entry.Key], request.Mode);

                component.Normalized = normalized is { } n ? Math.Round(n, 4) : null;
                component.Z = z is { } score ? Math.Round(score, 4) : null;
                component.Note = note;

                if (normalized is { } value)
                {
                    present += entry.Weight;
                    sum += entry.Weight * value;
                }
                else
                {
                    (result.Missing ??= []).Add(entry.Key);
                }
            }

            result.Components.Add(component);
        }

        result.Coverage = Math.Round(present / total, 4);

        if (present > 0)
        {
            result.Score = Math.Round(sum / present * 100, 2);
        }
        else
        {
            result.Excluded = "None of the profile's components has a value for him.";
        }

        return result;
    }

    private static (double Value, bool Estimated)? Raw(Entry entry, ScorePlayer player, PeerPool context)
    {
        switch (entry.Kind)
        {
            case "rating":
                return player.Rating is > 0 ? (player.Rating.Value, false) : null;
            case "attribute":
                return player.Attribute(entry.Attribute!);
            default:
                // A player without minutes has no season stats (the game reads them as 0, not as missing): leave him out of the stat
                // components, as the percentiles do, instead of scoring that 0 and bending the distribution of those who played.
                // Price metrics come from his contract, not the season stats, so they stay (a metric made only of price leaves).
                if (player.Minutes <= 0 && !entry.Metrics!.All(m => PercentileMetrics.Leaves(m).All(leaf => leaf.Group == PercentileMetrics.PriceGroup)))
                {
                    return null;
                }

                double total = 0;

                foreach (var metric in entry.Metrics!)
                {
                    if (metric.Value(player.Peer, context) is not { } value)
                    {
                        return null;
                    }

                    total += value;
                }

                return (total, false);
        }
    }

    private static (double? Normalized, double? Z, string? Note) Normalize(Entry entry, double value, Distribution pool, Mode mode)
    {
        // In cap mode a component without a ceiling falls back to the percentile (the preset says so for a stand-in metric).
        if (mode == Mode.Cap && entry.Cap is null)
        {
            mode = Mode.Percentile;
        }

        if (mode == Mode.Cap)
        {
            var share = Math.Clamp((value - entry.Floor) / (entry.Cap!.Value - entry.Floor), 0, 1);
            return (entry.LowerIsBetter ? 1 - share : share, null, null);
        }

        if (pool.Values.Count < MinValues)
        {
            return (null, null, $"fewer than {MinValues} players in the pool have a value, so there is nothing to normalise against");
        }

        switch (mode)
        {
            case Mode.Percentile:
                return (PercentileMath.Rank(pool.Values, value, entry.LowerIsBetter) / 100, null, null);

            case Mode.MinMax:
                if (pool.AllEqual)
                {
                    return (0.5, null, null);
                }

                return ((entry.LowerIsBetter ? pool.Max - value : value - pool.Min) / (pool.Max - pool.Min), null, null);

            default:
                if (pool.Std <= Tolerance)
                {
                    return (0.5, 0, null);
                }

                var z = (value - pool.Mean) / pool.Std * (entry.LowerIsBetter ? -1 : 1);
                return (NormalCdf(z), z, null);
        }
    }

    /// <summary>The standard normal's cumulative distribution: 0.5 at the mean, 0.84 one deviation above (Abramowitz-Stegun 7.1.26, error under 1.5e-7).</summary>
    internal static double NormalCdf(double z)
    {
        var x = Math.Abs(z) / Math.Sqrt(2);
        var t = 1 / (1 + 0.3275911 * x);
        var poly = ((((1.061405429 * t - 1.453152027) * t) + 1.421413741) * t - 0.284496736) * t + 0.254829592;
        var erf = 1 - poly * t * Math.Exp(-x * x);
        return 0.5 * (1 + (z < 0 ? -erf : erf));
    }

    // Ties share a rank (1, 1, 3): the number of players with a better score, plus one.
    private static void RankPlayers(List<FunctionScorePlayer> players)
    {
        var scores = players.Where(p => p.Score is not null).ToList();

        foreach (var player in scores)
        {
            player.Rank = 1 + scores.Count(other => other.Score!.Value > player.Score!.Value + Tolerance);
        }
    }
}
