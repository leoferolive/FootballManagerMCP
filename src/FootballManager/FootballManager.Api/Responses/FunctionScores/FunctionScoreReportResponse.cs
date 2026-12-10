namespace FootballManager.Api.Responses.FunctionScores;

public class FunctionScoreReportResponse
{
    public required string Pool { get; set; }
    public string? Competition { get; set; }
    public string? Date { get; set; }
    public required string Normalization { get; set; }
    public int MinMinutes { get; set; }
    public int PoolRead { get; set; }

    /// <summary>Players the values were normalised over.</summary>
    public int PoolSize { get; set; }

    public string? PositionGroup { get; set; }
    public List<FunctionScoreProfileEntryResponse> Profile { get; set; } = [];

    /// <summary>Best first; players that couldn't be scored last, with their reason.</summary>
    public List<FunctionScorePlayerResponse> Players { get; set; } = [];

    public int Scored { get; set; }
    public List<int>? NotFound { get; set; }
    public List<string>? Warnings { get; set; }
}

public class FunctionScoreProfileEntryResponse
{
    public required string Key { get; set; }
    public required string Kind { get; set; }
    public double Weight { get; set; }
    public bool LowerIsBetter { get; set; }
    public double? Cap { get; set; }
    public double? Floor { get; set; }
}

public class FunctionScorePlayerResponse
{
    public int PlayerId { get; set; }
    public required string Name { get; set; }
    public int? Age { get; set; }
    public string? Club { get; set; }
    public int Minutes { get; set; }
    public int? Rank { get; set; }

    /// <summary>0-100.</summary>
    public double? Score { get; set; }

    /// <summary>The share of the profile's weight that had a value.</summary>
    public double Coverage { get; set; }

    /// <summary>True when an attribute counted by the middle of a range.</summary>
    public bool Estimated { get; set; }

    public List<FunctionScoreComponentResponse> Components { get; set; } = [];
    public List<string>? Missing { get; set; }
    public string? Excluded { get; set; }
}

public class FunctionScoreComponentResponse
{
    public required string Key { get; set; }
    public double Weight { get; set; }
    public double? Raw { get; set; }

    /// <summary>0-1, higher always better.</summary>
    public double? Normalized { get; set; }

    public double? Z { get; set; }
    public bool? Estimated { get; set; }
    public string? Note { get; set; }
}

/// <summary>Players as a header and rows (format table), or as CSV text (format csv; the MCP tool returns just that text).</summary>
public class PlayerTableResponse
{
    public required string Format { get; set; }
    public int Count { get; set; }

    /// <summary>How many the list holds, when more than the table has.</summary>
    public int? Total { get; set; }

    public string? Pool { get; set; }
    public string? Normalization { get; set; }
    public string? Competition { get; set; }
    public string? Date { get; set; }
    public List<string>? Columns { get; set; }
    public List<List<object?>>? Rows { get; set; }

    /// <summary>CSV: header line then one line per player, ';' between fields, '.' as the decimal separator, LF line ends.</summary>
    public string? Csv { get; set; }

    public List<string>? Warnings { get; set; }
}
