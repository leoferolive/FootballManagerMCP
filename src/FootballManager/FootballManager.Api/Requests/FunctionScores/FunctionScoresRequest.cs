namespace FootballManager.Api.Requests.FunctionScores;

public class FunctionScoresRequest
{
    /// <summary>
    /// The profile: "component:weight" (repeat the parameter). A component is a catalogue metric ("tacklesCompletedPer90", a composite),
    /// a sum "a+b" (write the plus as %2B) of metrics, "attr.&lt;Attribute&gt;" or "rating". Weights come from the caller; the server has none.
    /// </summary>
    public List<string> Profile { get; set; } = [];

    /// <summary>FM ids to score (repeat the parameter), at most 200; left out: every player of the pool. Required for the players pool.</summary>
    public List<int>? Players { get; set; }

    /// <summary>league (default), search, shortlist, recommendations, squad or players.</summary>
    public string? Pool { get; set; }

    /// <summary>For the squad pool: which squad of the user's club to score (key, id or name, as GET squad takes it); the first team when left out.</summary>
    public string? Squad { get; set; }

    /// <summary>For the league pool: the competition whose clubs are read, as get_player_percentiles takes it; the user's league when left out.</summary>
    public string? Competition { get; set; }

    /// <summary>GK, CB, FB, DM, CM, AM, W or ST: only players who can play it are in the pool.</summary>
    public string? PositionGroup { get; set; }

    /// <summary>Season minutes a player needs, 0-5000; 900 when the profile has a stat or the rating, else 0.</summary>
    public int? MinMinutes { get; set; }

    /// <summary>percentile (default), minmax, zscore or cap.</summary>
    public string? Normalization { get; set; }

    /// <summary>
    /// For cap: "component:ceiling" (repeat the parameter), the value that scores the full mark. For a component where less is better
    /// (flipped by the catalogue or by invert) the ceiling scores ZERO and a value at the floor (0) scores the full mark.
    /// </summary>
    public List<string>? Caps { get; set; }

    /// <summary>For cap: "component:floor" (repeat the parameter), the value that scores zero.</summary>
    public List<string>? Floors { get; set; }

    /// <summary>Components where less is better though the catalogue doesn't say so (repeat the parameter).</summary>
    public List<string>? Invert { get; set; }

    /// <summary>Most players listed when the whole pool is scored, 1-200 (50 by default).</summary>
    public int? Limit { get; set; }

    /// <summary>For the search pool: how many of its results to rank, 1-5000 (2000 by default).</summary>
    public int? ScanLimit { get; set; }

    /// <summary>For the league pool: read the clubs again even if read on this game date.</summary>
    public bool Refresh { get; set; }

    /// <summary>For the search pool: how many of the ranked results are read in full, 1-200 (default 200).</summary>
    public int? ReadLimit { get; set; }

    /// <summary>json (default), table or csv.</summary>
    public string? Format { get; set; }

    /// <summary>For table and csv: the keys to write (repeat the parameter).</summary>
    public List<string>? Columns { get; set; }

    /// <summary>
    /// Metrics defined by the caller: "name:metric:weight" (repeat the parameter, once per part): a weighted sum of catalogue metrics
    /// (weights may be negative) usable by its name as a profile key or a column. The weights are the caller's; the server has none.
    /// </summary>
    public List<string>? Derived { get; set; }

    /// <summary>
    /// Ratios defined by the caller: "name:numerator/denominator" or "name:numerator/denominator*scale" (repeat the parameter), each side a catalogue metric,
    /// a price metric (valueMin, valueMax, valueMid, wageAmount) or a derived metric; usable like a derived metric. E.g. "bang:er/valueMid*1000000".
    /// </summary>
    public List<string>? Ratios { get; set; }

    /// <summary>Leave out of the pool players whose value (valueMid, the user's currency) is above this; players with no value read stay.</summary>
    public double? MaxValue { get; set; }

    /// <summary>Leave out of the pool players whose wage (wageAmount, raw GBP per week) is above this; players with no wage read stay.</summary>
    public double? MaxWage { get; set; }

    /// <summary>For table and csv: after each metric column a "&lt;key&gt;.pct" column with his percentile (0-100, higher always better) among the scored pool.</summary>
    public bool ColumnPercentiles { get; set; }
}
