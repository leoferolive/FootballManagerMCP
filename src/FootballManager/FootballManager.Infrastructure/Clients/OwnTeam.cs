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
        catch
        {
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

        // Requests fan out in parallel: one restores, the others wait and find it done.
        await state.Gate.WaitAsync(cancellationToken);

        try
        {
            if (state.IsLost)
            {
                await RestoreAsync(bridge, cancellationToken);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            throw new GameUnavailableException(
                "The game's current team may still be another team (a previous team read couldn't put yours back, and " +
                "trying again failed too). Nothing was read or changed: try again once the game answers.",
                exception);
        }
        finally
        {
            state.Gate.Release();
        }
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

    public SemaphoreSlim Gate { get; } = new(1, 1);
}
