namespace FootballManager.Domain.Scouting;

/// <summary>How a condition of the player search's filter editor compares its value.</summary>
public enum SearchComparison
{
    AtLeast,
    AtMost,
    Between,
    NotBetween,
    Is,
    IsNot
}

/// <summary>How a condition joins the one above it in the filter editor: its toggle is on for And, off for Or.</summary>
public enum SearchLogicalOperator
{
    And,
    Or
}

/// <summary>
/// A condition to add to the player search's filter editor, e.g. minutes at least 1000, or the division being one of
/// several. The condition and the values are named as the game does, in its display language.
/// </summary>
public class SearchCondition
{
    /// <summary>The condition's name in the game's add-condition list, e.g. "Minutos" or "Divisão".</summary>
    public string Condition { get; set; } = "";

    /// <summary>The lowest value, for conditions with numeric steps (minutes: 0, 1000, 2000, 3000, 4000, 5000).</summary>
    public int? Min { get; set; }

    /// <summary>The highest value, for conditions with numeric steps.</summary>
    public int? Max { get; set; }

    /// <summary>
    /// Values picked by name (a division, ...): one condition row each, joined with Or; the first joins as
    /// <see cref="Operator"/> says.
    /// </summary>
    public List<string> Values
    {
        get => _values ??= [];
        set => _values = value;
    }

    private List<string>? _values;

    /// <summary>Left out: at least for a minimum, at most for a maximum, between for both, is for values.</summary>
    public SearchComparison? Compare { get; set; }

    /// <summary>How the condition (its first row) joins the one above it; And when left out.</summary>
    public SearchLogicalOperator? Operator { get; set; }

    /// <summary>The rows the editor holds for it: one, or one per value (the first joins as asked, the rest with Or).</summary>
    public IEnumerable<SearchConditionRow> Rows()
    {
        return Values.Count == 0
            ? [new SearchConditionRow(this, null, Operator ?? SearchLogicalOperator.And)]
            : Values.Select((value, index) => new SearchConditionRow(
                this, value, index == 0 ? Operator ?? SearchLogicalOperator.And : SearchLogicalOperator.Or));
    }
}

/// <summary>One row of the filter editor to add for a <see cref="SearchCondition"/>.</summary>
public sealed record SearchConditionRow(SearchCondition Condition, string? Value, SearchLogicalOperator Operator);

/// <summary>A condition the game's filter editor holds, as read back.</summary>
public class SearchConditionState
{
    public string? Name { get; set; }
    public bool Enabled { get; set; }
    public SearchComparison? Comparison { get; set; }

    /// <summary>The comparison as the game labels it.</summary>
    public string? ComparisonText { get; set; }

    public string? Min { get; set; }
    public string? Max { get; set; }

    /// <summary>The picked value, for conditions that pick one.</summary>
    public string? Value { get; set; }

    public SearchLogicalOperator? Operator { get; set; }
}

/// <summary>One step of a run's conditions, checked against what the game holds after.</summary>
public class SearchStep
{
    public required string Description { get; set; }

    /// <summary>"Done" or "Failed".</summary>
    public required string Status { get; set; }

    public string? Detail { get; set; }
}
