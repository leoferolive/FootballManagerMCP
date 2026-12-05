using FootballManager.Domain.Players;

namespace FootballManager.Domain.Scouting;

/// <summary>The first results of the game's player search, read with only their season numbers (to rank them before reading the best in full).</summary>
public class ScoutedSearchScan
{
    /// <summary>How many results the search holds.</summary>
    public int Total { get; set; }

    public List<ScoutedSearchRow> Rows { get; set; } = [];
}

/// <summary>
/// A search result's place in the game's list, who he is and his season numbers (null when he has no minutes), and his
/// scout's grade when the scan read it.
/// </summary>
public record ScoutedSearchRow(int Position, int Id, PlayerSeasonDetail? Detail, int? Grade = null);

/// <summary>A place in the search's results and the player the ranking saw there.</summary>
public record ScoutedPlace(int Position, int Id);
