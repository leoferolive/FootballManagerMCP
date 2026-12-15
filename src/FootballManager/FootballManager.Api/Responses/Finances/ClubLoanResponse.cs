using FootballManager.Api.Responses.Common;

namespace FootballManager.Api.Responses.Finances;

/// <summary>A loan the club repays; display texts are the game's, in the user's currency.</summary>
public class ClubLoanResponse
{
    public required string Title { get; set; }

    /// <summary>The amount borrowed: amount raw, display the game's text.</summary>
    public MoneyResponse? Borrowed { get; set; }

    /// <summary>What is left to repay (display only).</summary>
    public MoneyResponse? Remaining { get; set; }

    public MoneyResponse? MonthlyRepayment { get; set; }
    public string? Interest { get; set; }
    public string? StartDate { get; set; }
    public string? EndDate { get; set; }
}
