namespace FootballManager.Api.Requests.Flow;

public class ContinueGameRequest
{
    /// <summary>How far to go: next_step, next_event (the default), next_match or date.</summary>
    public string? Until { get; set; }

    /// <summary>For until=date: the day to go up to, as yyyy-MM-dd.</summary>
    public string? Date { get; set; }

    /// <summary>The cap on clicks (1-100, 30 by default).</summary>
    public int? MaxPresses { get; set; }
}
