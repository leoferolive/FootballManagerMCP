namespace FootballManager.Api.Responses.Promises;

/// <summary>The promises the user's manager has made and the players' concerns. Values the game didn't answer are left out.</summary>
public class PromiseReportResponse
{
    /// <summary>How many promises are listed.</summary>
    public int Count { get; set; }

    public List<PromiseResponse> Promises { get; set; } = [];

    /// <summary>True when the concerns were read; false when not asked for or unreadable (see warnings).</summary>
    public bool ConcernsRead { get; set; }

    /// <summary>Squad players with a reason to be unhappy; players with none are not listed. Left out unless read.</summary>
    public List<PlayerConcernsResponse>? Concerns { get; set; }

    /// <summary>What is missing or uncertain, to pass on to the user.</summary>
    public List<string>? Warnings { get; set; }
}

public class PromiseResponse
{
    public PromiseRecipientResponse Recipient { get; set; } = new();
    public string? Title { get; set; }
    public string? Description { get; set; }
    public string? StartDate { get; set; }
    public string? EndDate { get; set; }
    public int? DaysRemaining { get; set; }
    public double? TimePassedPercent { get; set; }
    public string? TimeLeft { get; set; }
    public string? Status { get; set; }
    public int? ProgressFlag { get; set; }
    public int? StatusIcon { get; set; }
    public bool Active { get; set; }
    public PromiseTargetResponse? Target { get; set; }
}

public class PromiseRecipientResponse
{
    public int? Id { get; set; }
    public string? Name { get; set; }
    public bool IsPlayer { get; set; }
}

public class PromiseTargetResponse
{
    public string? Title { get; set; }
    public string? Progress { get; set; }
    public double? Current { get; set; }
    public double? Goal { get; set; }
}

public class PlayerConcernsResponse
{
    public int? Id { get; set; }
    public string? Name { get; set; }
    public List<string> Reasons { get; set; } = [];
    public List<HappinessAreaResponse> Areas { get; set; } = [];
}

public class HappinessAreaResponse
{
    public string Area { get; set; } = string.Empty;
    public int Severity { get; set; }
    public string? Description { get; set; }
}
