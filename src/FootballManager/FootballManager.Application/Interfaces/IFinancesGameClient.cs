using FootballManager.Domain.Finances;

namespace FootballManager.Application.Interfaces;

/// <summary>
/// Reads the user's club's finances in the running game. Throws <see cref="Exceptions.GameUnavailableException"/> when
/// the game can't be reached.
/// </summary>
public interface IFinancesGameClient
{
    Task<ClubFinances> GetFinancesAsync(CancellationToken cancellationToken = default);
}
