using FootballManager.Api.Responses.Common;

namespace FootballManager.Api.Responses.Tactics;

public class PositionAssignmentResponse
{
    /// <summary>FM's abbreviation, with L/R for the side of a central line: "DC", "DCL", "MCR", ...</summary>
    public string? Position { get; set; }

    /// <summary>The game's identifier for the role (e.g. "CentreForward"), as set_tactic takes it.</summary>
    public string? RoleKey { get; set; }

    public string? Role { get; set; }
    public string? RoleShortName { get; set; }

    /// <summary>0-20, the game's stars (20 = five).</summary>
    public RatingResponse? Rating { get; set; }

    public List<RoleRatingResponse> RoleOptions { get; set; } = [];

    /// <summary>The slot's player instructions in this phase: only groups with an option set or locked (a group left out is not set); absent when not read (see includePlayerInstructions and warnings).</summary>
    public List<PlayerInstructionStateResponse>? Instructions { get; set; }
}
