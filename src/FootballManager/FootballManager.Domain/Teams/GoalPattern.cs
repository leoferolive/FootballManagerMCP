namespace FootballManager.Domain.Teams;

/// <summary>
/// Goals and the assists for them, counted different ways. The keys of the dictionaries are the game's identifiers
/// (property names, not display text) or this tool's own period labels; what the game only labels with its display
/// text (shot and assist types) is a list of label and count, so no key depends on the game's language.
/// </summary>
public class GoalPattern
{
    /// <summary>Goals per period of the match: "1-15", "16-30", "31-45", "46-60", "61-75", "76-90", "90+".</summary>
    public Dictionary<string, int> ByMinute { get; set; } = [];

    /// <summary>Goals per shot location, by the game's location identifier (e.g. "SixYardBox").</summary>
    public Dictionary<string, int> ByShotLocation { get; set; } = [];

    /// <summary>Goals per shot type: the game's label (display text, in its language) with the count.</summary>
    public List<LabelledCount> ByShotType { get; set; } = [];

    /// <summary>Goals per position of the scorer, by the game's position identifier (e.g. "Striker").</summary>
    public Dictionary<string, int> ByScorerPosition { get; set; } = [];

    /// <summary>Assists per location, by the game's identifier (e.g. "InsideBox").</summary>
    public Dictionary<string, int> AssistsByLocation { get; set; } = [];

    /// <summary>Assists per type: the game's label (display text, in its language) with the count.</summary>
    public List<LabelledCount> AssistsByType { get; set; } = [];

    /// <summary>The game's own one-line findings, in its words. Left out when the game had no data to write them from.</summary>
    public List<string> Notes { get; set; } = [];
}
