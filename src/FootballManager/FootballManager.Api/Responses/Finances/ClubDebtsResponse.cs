using FootballManager.Api.Responses.Common;

namespace FootballManager.Api.Responses.Finances;

/// <summary>What the club owes (amounts raw, see rawUnit).</summary>
public class ClubDebtsResponse
{
    public MoneyResponse? Total { get; set; }
    public MoneyResponse? Net { get; set; }

    /// <summary>Transfer fees owed to other clubs less what they owe the club: below zero when it's owed more.</summary>
    public MoneyResponse? TransferDebt { get; set; }

    /// <summary>Left out when the club has none.</summary>
    public List<ClubLoanResponse>? Loans { get; set; }

    /// <summary>Transfer fees paid in instalments, by the club or to it; left out when there are none.</summary>
    public List<TransferClauseResponse>? Instalments { get; set; }
}
