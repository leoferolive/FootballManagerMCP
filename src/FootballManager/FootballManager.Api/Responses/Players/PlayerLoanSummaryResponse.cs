namespace FootballManager.Api.Responses.Players;

public class PlayerLoanSummaryResponse
{
    /// <summary>The club holding his contract.</summary>
    public string? FromClub { get; set; }

    /// <summary>The club he is on loan at.</summary>
    public string? ToClub { get; set; }

    /// <summary>yyyy-MM-dd.</summary>
    public string? EndDate { get; set; }
}
