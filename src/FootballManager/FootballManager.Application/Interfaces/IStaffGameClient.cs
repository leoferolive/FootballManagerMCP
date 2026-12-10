using FootballManager.Domain.Staff;

namespace FootballManager.Application.Interfaces;

/// <summary>
/// Reads the user's club's staff in the running game. Throws <see cref="Exceptions.GameUnavailableException"/> when
/// the game can't be reached.
/// </summary>
public interface IStaffGameClient
{
    Task<ClubStaff> GetStaffAsync(CancellationToken cancellationToken = default);
}
