using FootballManager.Api.Responses.Common;

namespace FootballManager.Api.Responses.Finances;

/// <summary>One squad status's basic wages, with the most the game advises paying a player of that status.</summary>
public class SquadStatusWagesResponse
{
    public required string SquadStatus { get; set; }
    public int Players { get; set; }

    /// <summary>Their wages together: amount per week (raw), display the game's text.</summary>
    public MoneyResponse? Total { get; set; }

    public MoneyResponse? Average { get; set; }
    public MoneyResponse? Highest { get; set; }

    /// <summary>The game's advice: the most to pay one player of this status (display only).</summary>
    public MoneyResponse? AdvisedMaximum { get; set; }

    /// <summary>Only when the game flags these wages as over what the club should pay.</summary>
    public bool? IsOverWages { get; set; }
}
