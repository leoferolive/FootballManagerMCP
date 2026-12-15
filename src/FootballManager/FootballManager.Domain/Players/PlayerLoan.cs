using FootballManager.Domain.Common;
using FootballManager.Domain.Transfers;

namespace FootballManager.Domain.Players;

/// <summary>The terms of a loan, as the loaned-out player's own loan contract shows them (text in the game's display language).</summary>
public class PlayerLoan
{
    /// <summary>yyyy-MM-dd; null when the game gives none.</summary>
    public string? StartDate { get; set; }

    /// <summary>His wage during the loan, with the game's text and the raw number (see <see cref="MoneyValue.RawUnit"/>).</summary>
    public MoneyValue? Wage { get; set; }

    /// <summary>What the club he is on loan at pays of it, as the game writes it, e.g. "6,5K € p/m for the duration of the loan".</summary>
    public string? WageContribution { get; set; }

    /// <summary>The fee the club he is on loan at pays each month he plays: the game's text only (the raw unit isn't verified).</summary>
    public MoneyValue? MonthlyFee { get; set; }

    /// <summary>The fee it pays each month he isn't used, when the game sets one: the game's text only.</summary>
    public MoneyValue? UnusedMonthlyFee { get; set; }

    /// <summary>The loan's clauses: whether he can be recalled, play in cups or against his club, ...; null when none.</summary>
    public List<ContractAddOn>? Terms { get; set; }

    /// <summary>Its options: an option or obligation to buy, his preferred position and role, ...; null when none.</summary>
    public List<ContractAddOn>? Options { get; set; }
}
