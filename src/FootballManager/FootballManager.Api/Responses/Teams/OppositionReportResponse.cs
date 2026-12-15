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
