using FootballManager.Domain.Finances;

namespace FootballManager.Application.Interfaces;

/// <summary>
/// Reads the user's club's finances in the running game. Throws <see cref="Exceptions.GameUnavailableException"/> when
/// the game can't be reached.
/// </summary>
public interface IFinancesGameClient
{
    Task<ClubFinances> GetFinancesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds to the finances <see cref="GetFinancesAsync"/> returned what costs reads of its own: this and last season's income and
    /// spending with their lines, the debts, the transfer clauses, the wages per squad status with the game's advised maximum, the
    /// projections and this season's transfer spending. A screen the game doesn't let the manager see is left out.
    /// </summary>
    Task AddDetailsAsync(ClubFinances finances, CancellationToken cancellationToken = default);
}
