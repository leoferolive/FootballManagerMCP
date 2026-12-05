namespace FootballManager.Api.Responses.Status;

public class CareerStatusResponse
{
    /// <summary>The in-game date, "2028-07-12".</summary>
    public DateOnly? Date { get; set; }

    public string? Team { get; set; }
}
