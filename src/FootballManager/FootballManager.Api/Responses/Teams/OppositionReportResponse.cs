namespace FootballManager.Api.Responses.Teams;

/// <summary>A team's opposition report overview and team news. Texts are the game's, in its language.</summary>
public class OppositionReportResponse
{
    public int TeamId { get; set; }
    public string TeamName { get; set; } = string.Empty;
    public string? Scout { get; set; }
    public string? Assessment { get; set; }
    public ReportPlayerResponse? KeyPlayer { get; set; }
    public List<ReportNoteResponse> Strengths { get; set; } = [];
    public List<ReportNoteResponse> Weaknesses { get; set; } = [];
    public List<InjuredPlayerResponse> Injuries { get; set; } = [];
    public string? ReturnsNote { get; set; }
    public List<BannedPlayerResponse> Suspensions { get; set; } = [];

    /// <summary>Only with include=expectedLineup: the line-up the game expects, with roles and duties as keys.</summary>
    public ExpectedLineupResponse? ExpectedLineup { get; set; }

    /// <summary>Only with include=tactics: the expected tactical style, its instruction keys and the manager's profile.</summary>
    public ExpectedTacticsResponse? ExpectedTactics { get; set; }

    /// <summary>Only with include=formations: the shapes used and faced, from the Data Hub.</summary>
    public FormationAnalysisResponse? Formations { get; set; }

    /// <summary>Only with include=goalAnalysis: how the team scores and concedes, and the game's set-piece notes.</summary>
    public GoalAnalysisResponse? GoalAnalysis { get; set; }

    /// <summary>What is missing or uncertain, to pass on to the user.</summary>
    public List<string>? Warnings { get; set; }
}

public class ReportNoteResponse
{
    public string Topic { get; set; } = string.Empty;
    public string Detail { get; set; } = string.Empty;
}

public class ReportPlayerResponse
{
    public int? PlayerId { get; set; }
    public string? Name { get; set; }
}

public class InjuredPlayerResponse
{
    public int? PlayerId { get; set; }
    public string? Name { get; set; }
    public string? Positions { get; set; }
    public string? Injury { get; set; }

    /// <summary>Days until the expected return: the number to compare; <c>return</c> is the game's text for it.</summary>
    public int? ReturnDays { get; set; }

    public string? Return { get; set; }
}

public class BannedPlayerResponse
{
    public int? PlayerId { get; set; }
    public string? Name { get; set; }
    public string? Reason { get; set; }
    public int? MatchesRemaining { get; set; }
    public string? Scope { get; set; }
}

public class ExpectedLineupResponse
{
    public string? Formation { get; set; }
    public string? Summary { get; set; }
    public List<ExpectedPlayerResponse> Players { get; set; } = [];
}

public class ExpectedPlayerResponse
{
    public int? PlayerId { get; set; }
    public string? Name { get; set; }

    /// <summary>The position's English code.</summary>
    public string? Position { get; set; }

    /// <summary>Role and duty keys (the same as get_tactics' role keys), in possession.</summary>
    public string? Role { get; set; }

    public string? Duty { get; set; }
    public string? OutOfPossessionRole { get; set; }
    public string? OutOfPossessionDuty { get; set; }
}

public class ExpectedTacticsResponse
{
    public string? Style { get; set; }
    public string? StyleDescription { get; set; }
    public List<string> InPossessionInstructions { get; set; } = [];
    public List<string> OutOfPossessionInstructions { get; set; } = [];
    public ManagerProfileResponse? Manager { get; set; }
}

public class ManagerProfileResponse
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
    public List<string> TendsTo { get; set; } = [];
    public List<string> TendsNotTo { get; set; } = [];
}

public class FormationAnalysisResponse
{
    public FormationPhasesResponse Used { get; set; } = new();
    public FormationPhasesResponse Faced { get; set; } = new();
}

public class FormationPhasesResponse
{
    public List<FormationUsageResponse> InPossession { get; set; } = [];
    public List<FormationUsageResponse> OutOfPossession { get; set; } = [];
}

public class FormationUsageResponse
{
    public string Formation { get; set; } = string.Empty;
    public int Minutes { get; set; }
    public double MinutesPercentage { get; set; }
    public int Starts { get; set; }
    public int Chances { get; set; }
    public int? MinutesPerChance { get; set; }
}

public class GoalAnalysisResponse
{
    public GoalPatternResponse Scoring { get; set; } = new();
    public GoalPatternResponse Conceding { get; set; } = new();
    public List<SetPieceNoteResponse> SetPieces { get; set; } = [];
}

public class GoalPatternResponse
{
    /// <summary>Goals per period: "1-15", "16-30", "31-45", "46-60", "61-75", "76-90", "90+".</summary>
    public Dictionary<string, int> ByMinute { get; set; } = [];

    /// <summary>Goals per shot location, by the game's identifier.</summary>
    public Dictionary<string, int> ByShotLocation { get; set; } = [];

    /// <summary>Goals per shot type: the game's label (its language) with the count.</summary>
    public List<LabelledCountResponse> ByShotType { get; set; } = [];

    public Dictionary<string, int> ByScorerPosition { get; set; } = [];
    public Dictionary<string, int> AssistsByLocation { get; set; } = [];
    public List<LabelledCountResponse> AssistsByType { get; set; } = [];
    public List<string> Notes { get; set; } = [];
}

public class LabelledCountResponse
{
    public string Label { get; set; } = string.Empty;
    public int Value { get; set; }
}

public class SetPieceNoteResponse
{
    public string Topic { get; set; } = string.Empty;
    public string Note { get; set; } = string.Empty;
}
