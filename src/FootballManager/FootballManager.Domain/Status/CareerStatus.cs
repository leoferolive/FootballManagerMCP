namespace FootballManager.Domain.Status;

/// <summary>Where the user's career stands in the open save.</summary>
public class CareerStatus
{
    /// <summary>The in-game date.</summary>
    public DateOnly? Date { get; set; }

    /// <summary>The user's team.</summary>
    public string? Team { get; set; }
}
