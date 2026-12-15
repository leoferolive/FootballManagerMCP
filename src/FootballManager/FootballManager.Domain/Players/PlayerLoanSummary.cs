namespace FootballManager.Domain.Players;

/// <summary>A player on loan: the public side of the loan (the club that holds his contract, the one he is at, when it ends).</summary>
public class PlayerLoanSummary
{
    /// <summary>The club holding his contract.</summary>
    public string? FromClub { get; set; }

    /// <summary>The club he is on loan at.</summary>
    public string? ToClub { get; set; }

    /// <summary>yyyy-MM-dd; null when the game doesn't give it.</summary>
    public string? EndDate { get; set; }
}
