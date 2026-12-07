using FootballManager.Domain.Matches;

namespace FootballManager.Application.Interfaces;

/// <summary>Reads the match the user is playing from the running game. Throws <see cref="Exceptions.GameUnavailableException"/> when it can't.</summary>
public interface ILiveMatchGameClient
{
    /// <summary>Returns the match in progress, or a <see cref="LiveMatch"/> with <see cref="LiveMatch.InMatch"/> false when none is.</summary>
    /// <param name="includePlayers">False skips reading the match players (the cards come from the numbers lists), for a lighter read.</param>
    Task<LiveMatch> GetLiveMatchAsync(bool includePlayers = true, CancellationToken cancellationToken = default);
}
