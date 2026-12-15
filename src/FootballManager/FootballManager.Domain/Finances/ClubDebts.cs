using FootballManager.Domain.Common;

namespace FootballManager.Domain.Finances;

/// <summary>What the club owes: the total counts an overdrawn balance with the loans. Amounts are raw numbers (see <see cref="MoneyValue.RawUnit"/>).</summary>
public class ClubDebts
{
    public MoneyValue? Total { get; set; }
    public MoneyValue? Net { get; set; }

    /// <summary>
    /// Transfer fees the club still has to pay other clubs, less what they still owe it: below zero when it's owed more
    /// than it owes.
    /// </summary>
    public MoneyValue? TransferDebt { get; set; }

    public List<ClubLoan> Loans { get; set; } = [];

    /// <summary>Transfer fees paid in instalments, by the club or to it, with the payments left.</summary>
    public List<TransferClause> Instalments { get; set; } = [];
}
