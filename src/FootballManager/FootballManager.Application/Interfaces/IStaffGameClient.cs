using FootballManager.Domain.Staff;

namespace FootballManager.Application.Interfaces;

/// <summary>
/// Reads the user's club's staff in the running game. Throws <see cref="Exceptions.GameUnavailableException"/> when
/// the game can't be reached.
/// </summary>
public interface IStaffGameClient
{
    /// <param name="includeResponsibilities">Also read who handles which responsibility (dozens of reads, seconds).</param>
    /// <param name="allTeams">With responsibilities: also the youth teams' groups, not only the first team's.</param>
    Task<ClubStaff> GetStaffAsync(bool includeResponsibilities, bool allTeams, CancellationToken cancellationToken = default);

    /// <summary>
    /// Names each member's department (from the board's quotas) and, with <paramref name="includeCoaching"/>, adds the departments'
    /// headcounts and limits, the training coaching categories (lead rating, workload, coaches) and each coach's assignments.
    /// </summary>
    Task AddCoachingAsync(ClubStaff staff, bool includeCoaching, CancellationToken cancellationToken = default);
}
