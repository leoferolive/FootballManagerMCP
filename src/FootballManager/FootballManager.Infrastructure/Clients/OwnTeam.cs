using FootballManager.Application.Exceptions;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos.Teams;

namespace FootballManager.Infrastructure.Clients;

// Reading another team's lineups passes it as the game's "team" context, which makes it the user's current team until
// another is passed: Human.Team then reads the other team. This passes the club's main team back.
internal static class OwnTeam
{
    public static async Task RestoreAsync(GameBridge bridge, CancellationToken cancellationToken = default)
    {
        // Not cancellable by default: the user's team has to come back whatever happened to the request.
        try
        {
            await bridge.GetRecordAsync<BridgeTeamDto>(
                BridgeQuery.FromHuman().Ref(TeamConstants.TeamContext, TeamConstants.OwnTeam).Props([GameConstants.Name]),
                cancellationToken,
                healOwnTeam: false);

            bridge.OwnTeamState.IsLost = false;
        }
        catch (Exception exception)
        {
            bridge.OwnTeamState.LastError = exception.Message;
            Interlocked.Increment(ref bridge.OwnTeamState.Failures);

            // The game may still have the other team as the current one: the bridge puts the user's back before it
            // serves the next request that relies on the human team.
            bridge.OwnTeamState.IsLost = true;
            throw;
        }
    }

    // Before a request that relies on the human team: puts it back if a restore failed earlier. Costs nothing otherwise.
    public static async Task EnsureAsync(GameBridge bridge, CancellationToken cancellationToken)
    {
        var state = bridge.OwnTeamState;

        if (!state.IsLost)
        {
            return;
        }

        // Requests fan out in parallel: one restores, the others wait and find it done. One that waited through a
        // failed attempt doesn't try again (each try can take the game's whole timeout): it's refused like that attempt.
        var seen = Volatile.Read(ref state.Failures);
        await state.Gate.WaitAsync(cancellationToken);

        try
        {
            if (!state.IsLost)
            {
                return;
            }

            if (Volatile.Read(ref state.Failures) != seen)
            {
                throw Refusal(state.LastError, null);
            }

            try
            {
                await RestoreAsync(bridge, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                throw Refusal(exception.Message, exception);
            }
        }
        finally
        {
            state.Gate.Release();
        }
    }

    private static GameUnavailableException Refusal(string? reason, Exception? inner)
    {
        return new GameUnavailableException(
            "A previous team read couldn't put the user's team back as the game's current team, and trying again failed " +
            $"too ({reason}). Nothing was read or changed. Tell the user to check which team is active in the game, " +
            "and try again once the game answers.",
            inner);
    }
}

/// <summary>Shared by every request of the process: whether the user's team may not be the game's current team.</summary>
internal sealed class OwnTeamState
{
    private volatile bool _isLost;

    public bool IsLost
    {
        get => _isLost;
        set => _isLost = value;
    }

    // Restore failures so far and the last one's reason, so requests that waited through a failed one don't retry.
    public int Failures;
    public string? LastError;

    public SemaphoreSlim Gate { get; } = new(1, 1);
}
