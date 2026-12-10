namespace FootballManager.Domain.FunctionScores;

/// <summary>Players as a header and rows of values, one per column asked for: no nested objects.</summary>
public class PlayerTable
{
    public List<string> Columns { get; set; } = [];

    /// <summary>Each row has one value per column: a number, text, true/false or null when he has none.</summary>
    public List<List<object?>> Rows { get; set; } = [];
}

/// <summary>How a list tool writes its players.</summary>
public enum OutputFormat
{
    Json,
    Table,
    Csv
}
