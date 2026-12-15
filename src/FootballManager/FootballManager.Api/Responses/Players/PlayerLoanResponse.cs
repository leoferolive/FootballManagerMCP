using FootballManager.Api.Responses.Common;
using FootballManager.Api.Responses.Transfers;

namespace FootballManager.Api.Responses.Players;

/// <summary>The terms of the loan of a player the club has on loan out (includeContracts, in the loanedOut list). Text is in the game's language.</summary>
public class PlayerLoanResponse
{
    public string? StartDate { get; set; }

    /// <summary>His wage during the loan: display is the game's text (quote it), amount the raw number (see rawUnit).</summary>
    public MoneyResponse? Wage { get; set; }

    /// <summary>What the club he is on loan at pays of it, as the game writes it.</summary>
    public string? WageContribution { get; set; }

    /// <summary>The fee paid each month he plays: the game's text only (display); its raw unit isn't verified.</summary>
    public MoneyResponse? MonthlyFee { get; set; }

    /// <summary>The fee paid each month he isn't used, when the game sets one: the game's text only (display).</summary>
    public MoneyResponse? UnusedMonthlyFee { get; set; }

    /// <summary>Recall, cup and other conditions; left out when there are none.</summary>
    public List<ContractAddOnResponse>? Terms { get; set; }

    /// <summary>An option or obligation to buy, his preferred position and role, ...; left out when there are none.</summary>
    public List<ContractAddOnResponse>? Options { get; set; }
}
