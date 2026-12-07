using FootballManager.Domain.Transfers;

namespace FootballManager.Application.Interfaces;

/// <summary>
/// Reads the club's transfer negotiations and the squad's contract and transfer situation from the running game. Throws
/// <see cref="Exceptions.GameUnavailableException"/> when the game can't be reached.
/// </summary>
public interface ITransfersGameClient
{
    Task<TransferSituation> GetSituationAsync(CancellationToken cancellationToken = default);
}
