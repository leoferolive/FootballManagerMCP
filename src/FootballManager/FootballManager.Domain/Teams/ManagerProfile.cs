namespace FootballManager.Domain.Teams;

/// <summary>A team's manager as the game's profile shows him. Every text is the game's, in its language: a label, not a key.</summary>
public class ManagerProfile
{
    public int? PersonId { get; set; }
    public string? Name { get; set; }
    public int? Age { get; set; }
    public string? CoachingStyle { get; set; }
    public string? LikelyStyle { get; set; }
    public string? PreferredFormation { get; set; }
    public string? SecondaryFormation { get; set; }
    public string? PreferredOutOfPossessionFormation { get; set; }
    public string? SecondaryOutOfPossessionFormation { get; set; }
    public string? PreferredAttackingFormation { get; set; }
    public string? PreferredDefensiveFormation { get; set; }
    public string? PreferredMentality { get; set; }
    public string? Personality { get; set; }

    /// <summary>The profile's "tends to" list.</summary>
    public List<string> TendsTo { get; set; } = [];

    /// <summary>The profile's "tends not to" list.</summary>
    public List<string> TendsNotTo { get; set; } = [];
}
