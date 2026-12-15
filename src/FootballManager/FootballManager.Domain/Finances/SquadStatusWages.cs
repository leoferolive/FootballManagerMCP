using FootballManager.Domain.Common;

namespace FootballManager.Domain.Finances;

/// <summary>
/// The basic wages of the players of one squad status ("Key player", "Rotation player", ...) as the wages screen writes
/// them, with the most the game advises paying a player of that status.
/// </summary>
public class SquadStatusWages
{
    /// <summary>The squad status, in the game's display language.</summary>
    public required string SquadStatus { get; set; }

    public int Players { get; set; }

    /// <summary>Their wages together: the raw number per week with the game's text in the screens' currency.</summary>
    public MoneyValue? Total { get; set; }

    /// <summary>The game's text only.</summary>
    public MoneyValue? Average { get; set; }

    /// <summary>The game's text only.</summary>
    public MoneyValue? Highest { get; set; }

    /// <summary>The game's advice: the most to pay one player of this status (its text only).</summary>
    public MoneyValue? AdvisedMaximum { get; set; }

    /// <summary>Set when the game flags these wages as over what the club should pay.</summary>
    public bool IsOverWages { get; set; }
}
