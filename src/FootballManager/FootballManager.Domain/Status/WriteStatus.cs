namespace FootballManager.Domain.Status;

/// <summary>Whether the plugin would let a change through now, and if not, why.</summary>
public class WriteStatus
{
    public bool Allowed { get; set; }

    public string? Reason { get; set; }
}
