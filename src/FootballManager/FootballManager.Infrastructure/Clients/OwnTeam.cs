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

            // An answer isn't proof: the game is asked which team is current (no context passed), and it must be the user's.
            await VerifyAsync(bridge, cancellationToken);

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

    // Asks the game whose team is current and whose the user's is. Both ids come from the game; with one unanswered nothing
    // can be said, so it passes (the restore's own answer stands).
    public static async Task<bool> IsOwnTeamCurrentAsync(GameBridge bridge, CancellationToken cancellationToken)
    {
        var record = await bridge.GetRecordAsync<BridgeCurrentTeamDto>(
            BridgeQuery.FromHuman().Props([GameConstants.TeamId, TeamConstants.OwnTeamIdPath]),
            cancellationToken,
            healOwnTeam: false);

        if (record.Values is not { Current: { } current, Own: { } own })
        {
            // Nothing can be said of the current team: it passes, but not unnoticed (once per process).
            if (bridge.OwnTeamState.FirstUnverifiable())
            {
                bridge.Warn("The game didn't answer Team.UniqueId / Club.MainTeam.UniqueId: whether the user's team is the current one can't be verified.");
            }

            return true;
        }

        return current == own;
    }

    private static async Task VerifyAsync(GameBridge bridge, CancellationToken cancellationToken)
    {
        if (!await IsOwnTeamCurrentAsync(bridge, cancellationToken))
        {
            throw new OwnTeamNotRestoredException();
        }
    }

    // Reads of another team make it the game's current one; the user's is put back after, whatever happened (a failure, a
    // cancellation). Reads of other teams can run in parallel (a league's clubs): while any is active the current team is
    // legitimately another, so their own requests skip the checks, and only the last one out restores and verifies. A
    // verification that fails there doesn't replace the read's answer (or its own error): the team stays marked lost and
    // the next request heals it, or the status says so.
    //
    // A read that didn't finish (the client gave up, the plugin keeps it up to its timeout) can still be applied after the
    // restore. The plugin doesn't serve in order (requests run apart, and a read spans game frames), so a check can pass
    // just before such a read lands: this narrows the gap, it can't close it. For the window, each request checks the
    // game's current team first and heals it; get_game_status checks it on every call and is the safety net.
    public static async Task<T> ReadOtherTeamAsync<T>(GameBridge bridge, Func<Task<T>> read)
    {
        var state = bridge.OwnTeamState;
        var finished = false;
        Interlocked.Increment(ref state.ActiveSwitches);
        state.InSwitch = true;

        try
        {
            var result = await read();
            finished = true;
            return result;
        }
        finally
        {
            if (!finished)
            {
                Volatile.Write(ref state.StaleUntil, Environment.TickCount64 + StaleWindowMs);
            }

            state.InSwitch = false;

            if (Interlocked.Decrement(ref state.ActiveSwitches) == 0)
            {
                try
                {
                    await RestoreAsync(bridge);
                }
                catch (OwnTeamNotRestoredException exception)
                {
                    bridge.Warn(exception.Message);
                }
            }
        }
    }

    // The plugin's own timeout for a request (BridgeServer.RequestTimeout, 75 s) and a margin.
    internal const long StaleWindowMs = 80_000;

    // Before a request that relies on the human team: puts it back if a restore failed earlier. Costs nothing otherwise.
    public static async Task EnsureAsync(GameBridge bridge, CancellationToken cancellationToken)
    {
        var state = bridge.OwnTeamState;

        // A read of another team in this flow carries its own team: it neither needs the user's nor can be refused for it.
        if (state.InSwitch)
        {
            return;
        }

        if (!state.IsLost && !await StaleMovedAsync(bridge, cancellationToken))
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

    // Within the window of a read that didn't finish: whether the game's current team moved off the user's.
    private static async Task<bool> StaleMovedAsync(GameBridge bridge, CancellationToken cancellationToken)
    {
        if (Environment.TickCount64 >= Volatile.Read(ref bridge.OwnTeamState.StaleUntil))
        {
            return false;
        }

        if (await IsOwnTeamCurrentAsync(bridge, cancellationToken))
        {
            return false;
        }

        bridge.OwnTeamState.IsLost = true;
        return true;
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

/// <summary>The game answered the restore but its current team is still not the user's own.</summary>
internal sealed class OwnTeamNotRestoredException()
    : GameUnavailableException("The game answered the restore but its current team is still not the user's own.");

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

    // When the plugin stops holding a read of another team the client gave up on (Environment.TickCount64): until then it may
    // still apply, and move the game's current team.
    public long StaleUntil;

    // Reads of other teams in progress (they can run in parallel), and whether this flow is one of them.
    public int ActiveSwitches;
    private readonly AsyncLocal<bool> _inSwitch = new();

    public bool InSwitch
    {
        get => _inSwitch.Value;
        set => _inSwitch.Value = value;
    }

    private int _unverifiableWarned;

    public bool FirstUnverifiable()
    {
        return Interlocked.Exchange(ref _unverifiableWarned, 1) == 0;
    }
    public string? LastError;

    public SemaphoreSlim Gate { get; } = new(1, 1);
}
