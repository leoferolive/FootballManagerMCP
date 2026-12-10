namespace FootballManager.Api.Responses.Staff;

/// <summary>The user's club's staff and what the game says about who handles which responsibilities. Values the game didn't answer are left out.</summary>
public class ClubStaffResponse
{
    /// <summary>How many people the game lists (staff and board).</summary>
    public int Count { get; set; }

    public List<StaffMemberResponse> Members { get; set; } = [];

    /// <summary>Who handles what. Only filled while the game's responsibilities screen is open (available says so).</summary>
    public StaffResponsibilitiesResponse Responsibilities { get; set; } = new();

    /// <summary>What is missing or uncertain, to pass on to the user.</summary>
    public List<string>? Warnings { get; set; }
}

public class StaffMemberResponse
{
    /// <summary>The game's id of the person.</summary>
    public int? Id { get; set; }

    public string? Name { get; set; }

    /// <summary>The job in the game's language.</summary>
    public string? Job { get; set; }

    /// <summary>The contract's last day (yyyy-MM-dd); left out for people without a contract (board).</summary>
    public string? ContractEnd { get; set; }

    /// <summary>Attributes 1 to 20; each one the game shows as "-" is left out. Left out entirely for board members.</summary>
    public StaffAttributesResponse? Attributes { get; set; }
}

public class StaffAttributesResponse
{
    public int? Attacking { get; set; }
    public int? Defending { get; set; }
    public int? Fitness { get; set; }
    public int? Tactical { get; set; }
    public int? Technical { get; set; }
    public int? GoalkeepingCoaching { get; set; }
    public int? WorkingWithYoungsters { get; set; }
    public int? Determination { get; set; }
    public int? Motivating { get; set; }
    public int? Adaptability { get; set; }
    public int? TacticalKnowledge { get; set; }
    public int? Negotiating { get; set; }
    public int? Physiotherapy { get; set; }
    public int? SportsScience { get; set; }
    public int? JudgingPlayerAbility { get; set; }
    public int? JudgingPlayerPotential { get; set; }
    public int? JudgingStaffAbility { get; set; }
}

public class StaffResponsibilitiesResponse
{
    /// <summary>False when the game didn't answer (its responsibilities screen is closed): the values below are then left out.</summary>
    public bool Available { get; set; }

    public int? AssignedToStaffCount { get; set; }
    public int? AssignedToHumanCount { get; set; }
    public bool? ManagerHandlesSetPieces { get; set; }
}
