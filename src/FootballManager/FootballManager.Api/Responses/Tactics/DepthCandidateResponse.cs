using FootballManager.Api.Responses.Common;
using FootballManager.Api.Responses.Players;

namespace FootballManager.Api.Responses.Tactics;

/// <summary>One squad player ranked for a tactical role, with condition and availability.</summary>
public class DepthCandidateResponse
{
    public int PlayerId { get; set; }
    public required string Name { get; set; }

    /// <summary>0-20, the game's stars (20 = five).</summary>
    public required RatingResponse Rating { get; set; }

    /// <summary>Physical condition in percent; null while injured.</summary>
    public int? Condition { get; set; }

    /// <summary>Match sharpness in percent.</summary>
    public int? MatchSharpness { get; set; }

    /// <summary>Only sent when true.</summary>
    public bool? IsInjured { get; set; }

    public bool? IsStarter { get; set; }
    public int? LineupIndex { get; set; }

    /// <summary>The same availability get_squad gives (available, reasons, warnings); left out for a player the squad read doesn't hold.</summary>
    public NextMatchResponse? NextMatch { get; set; }
}
