namespace FootballManager.Api.Responses.Status;

public class WriteStatusResponse
{
    /// <summary>False means: don't propose changes now.</summary>
    public bool Allowed { get; set; }

    /// <summary>Why changes are refused; left out when they're allowed.</summary>
    public string? Reason { get; set; }
}
