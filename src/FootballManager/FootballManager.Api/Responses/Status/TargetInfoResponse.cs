namespace FootballManager.Api.Responses.Status;

/// <summary>Only with several game targets.</summary>
public class TargetInfoResponse
{
    /// <summary>The target this status was read from.</summary>
    public string? Name { get; set; }

    /// <summary>The one connected target; null with none or with a conflict.</summary>
    public string? Active { get; set; }

    public bool Conflict { get; set; }
    public List<string> Connected { get; set; } = [];
}
