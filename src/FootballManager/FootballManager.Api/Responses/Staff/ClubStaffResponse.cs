namespace FootballManager.Api.Responses.Staff;

/// <summary>The user's club's staff. Values the game didn't answer are left out.</summary>
public class ClubStaffResponse
{
    /// <summary>How many people the game lists (staff and board).</summary>
    public int Count { get; set; }

    public List<StaffMemberResponse> Members { get; set; } = [];

    /// <summary>Who handles what: tabs only with includeResponsibilities (available false otherwise).</summary>
    public StaffResponsibilitiesResponse Responsibilities { get; set; } = new();

    /// <summary>What is missing or uncertain, to pass on to the user.</summary>
    public List<string>? Warnings { get; set; }
}

public class StaffMemberResponse
{
    /// <summary>The game's id of the person.</summary>
    public int? Id { get; set; }

    public string? Name { get; set; }

    /// <summary>The job in the game's language: not a stable key, don't match it across languages.</summary>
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
    /// <summary>True when the matrix was read; false when it wasn't asked for or the game didn't answer (see warnings).</summary>
    public bool Available { get; set; }

    /// <summary>The screen's tabs (ids 0-8); left out unless available.</summary>
    public List<ResponsibilityTabResponse>? Tabs { get; set; }
}

public class ResponsibilityTabResponse
{
    /// <summary>Stable within a game version; the name is the game's text in its language, not a key.</summary>
    public int? Id { get; set; }

    public string? Name { get; set; }

    public List<ResponsibilityGroupResponse> Groups { get; set; } = [];
}

public class ResponsibilityGroupResponse
{
    public int? Id { get; set; }

    public string? Name { get; set; }

    /// <summary>The team the group is about; the same group repeats per team.</summary>
    public int? TeamId { get; set; }

    public string? TeamName { get; set; }

    public bool FirstTeam { get; set; }

    /// <summary>Whether the game recommends staff (not the user) to be in control.</summary>
    public bool? RecommendedStaffInControl { get; set; }

    public List<ResponsibilityResponse> Items { get; set; } = [];
}

public class ResponsibilityResponse
{
    /// <summary>The game's text in its language.</summary>
    public string? Name { get; set; }

    public bool? UserInControl { get; set; }

    /// <summary>Whether the user may reassign it.</summary>
    public bool? CanChange { get; set; }

    /// <summary>Who handles it (the user's manager when the user does); left out when the game names nobody.</summary>
    public ResponsibilityOwnerResponse? InCharge { get; set; }
}

public class ResponsibilityOwnerResponse
{
    public int? Id { get; set; }

    public string? Name { get; set; }

    /// <summary>The job in the game's language: not a stable key.</summary>
    public string? Job { get; set; }
}
