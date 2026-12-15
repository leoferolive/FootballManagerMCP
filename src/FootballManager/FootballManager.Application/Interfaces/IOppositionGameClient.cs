using FootballManager.Domain.Teams;

namespace FootballManager.Application.Interfaces;

/// <summary>
/// Reads the opposition report of a team the game can be asked about (<see cref="ITeamsGameClient"/>). Reads only: the
/// user's own team is put back as the game's current one afterwards. Throws <see cref="Exceptions.GameUnavailableException"/>
/// when the game can't be reached.
/// </summary>
public interface IOppositionGameClient
{
    /// <summary>The team's report overview and team news, by the team's FM id, plus the optional <paramref name="sections"/>.</summary>
    Task<OppositionReport> GetOppositionReportAsync(
        int teamId, OppositionSections sections = OppositionSections.None, CancellationToken cancellationToken = default);
}
