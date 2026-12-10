namespace FootballManager.Domain.Staff;

/// <summary>
/// The user's club's staff (backroom and board) as the game's staff list holds them, and what the game says about who
/// handles which responsibilities. Reads only.
/// </summary>
public class ClubStaff
{
    public List<StaffMember> Members { get; set; } = [];

    public StaffResponsibilities Responsibilities { get; set; } = new();

    /// <summary>What to tell the user about what is missing or uncertain.</summary>
    public List<string> Warnings { get; set; } = [];
}

public class StaffMember
{
    /// <summary>The game's unique id of the person.</summary>
    public int? Id { get; set; }

    public string? Name { get; set; }

    /// <summary>The job as the game words it, in the game's language (e.g. "Treinador de Guarda-redes").</summary>
    public string? Job { get; set; }

    /// <summary>The contract's last day (yyyy-MM-dd), or null when the person has none (e.g. board members) or the game didn't say.</summary>
    public string? ContractEnd { get; set; }

    /// <summary>Null when the game gives the person no staff attributes (board members).</summary>
    public StaffAttributes? Attributes { get; set; }
}

/// <summary>
/// The game's staff attributes, 1 to 20. A value the game shows as "-" (not applicable to the person's job, or
/// not known to the user) is null, never a zero.
/// </summary>
public class StaffAttributes
{
    // Coaching.
    public int? Attacking { get; set; }
    public int? Defending { get; set; }
    public int? Fitness { get; set; }
    public int? Tactical { get; set; }
    public int? Technical { get; set; }
    public int? GoalkeepingCoaching { get; set; }
    public int? WorkingWithYoungsters { get; set; }

    // Mental.
    public int? Determination { get; set; }
    public int? Motivating { get; set; }
    public int? Adaptability { get; set; }
    public int? TacticalKnowledge { get; set; }
    public int? Negotiating { get; set; }

    // Medical and sports science.
    public int? Physiotherapy { get; set; }
    public int? SportsScience { get; set; }

    // Scouting and judging.
    public int? JudgingPlayerAbility { get; set; }
    public int? JudgingPlayerPotential { get; set; }
    public int? JudgingStaffAbility { get; set; }

    public bool HasAny => Attacking is not null || Defending is not null || Fitness is not null || Tactical is not null
        || Technical is not null || GoalkeepingCoaching is not null || WorkingWithYoungsters is not null
        || Determination is not null || Motivating is not null || Adaptability is not null || TacticalKnowledge is not null
        || Negotiating is not null || Physiotherapy is not null || SportsScience is not null
        || JudgingPlayerAbility is not null || JudgingPlayerPotential is not null || JudgingStaffAbility is not null;
}

/// <summary>
/// What the game answers about the responsibilities screen. The game answers these only while that screen is open:
/// otherwise every value is null and <see cref="Available"/> is false.
/// </summary>
public class StaffResponsibilities
{
    /// <summary>Whether the game answered at least one of the values below.</summary>
    public bool Available => AssignedToStaffCount is not null || AssignedToHumanCount is not null || ManagerHandlesSetPieces is not null;

    /// <summary>How many responsibilities are delegated to staff.</summary>
    public int? AssignedToStaffCount { get; set; }

    /// <summary>How many responsibilities the user keeps.</summary>
    public int? AssignedToHumanCount { get; set; }

    /// <summary>Whether the user's manager is the one in charge of set pieces.</summary>
    public bool? ManagerHandlesSetPieces { get; set; }
}
