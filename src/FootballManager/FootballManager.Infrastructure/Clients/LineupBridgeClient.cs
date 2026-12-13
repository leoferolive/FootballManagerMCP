using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos;
using FootballManager.Infrastructure.Dtos.Tactics;

namespace FootballManager.Infrastructure.Clients;

// How many of the eleven places of the active tactic's selection hold a player: one list read of just the player ids
// (the cheapest of the tactic reads; no effectiveness, which FM27 27.2.0 doesn't send anyway, see #154).
internal sealed class LineupBridgeClient(GameBridge bridge) : ILineupGameClient
{
    private const int Size = 11;

    public async Task<int?> CountSelectedAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var list = await bridge.GetListAsync<BridgeLineupSlotDto>(
                BridgeQuery.OnActiveTactic()
                    .Context(TacticConstants.InPossession, true)
                    .Each(TacticConstants.TeamSelectionIndex, 0, Size - 1)
                    .Props([TacticConstants.LineupPlayerId]),
                cancellationToken,
                gapsExpected: true);

            return Count(list.Items);
        }
        catch (Exception exception) when (exception is GameUnavailableException or GameIncompatibleException or GameRejectedException
                                          or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    // Null unless the game answered every place: a place it didn't answer or rejected is unknown, not empty.
    internal static int? Count(IReadOnlyList<BridgeRecordDto<BridgeLineupSlotDto>> items)
    {
        if (items.Count < Size)
        {
            return null;
        }

        var unanswered = items.Any(item => item.Pending?.Contains(TacticConstants.LineupPlayerId) == true
                                           || item.Errors?.ContainsKey(TacticConstants.LineupPlayerId) == true);

        return unanswered ? null : items.Count(item => item.Values.PlayerId is > 0);
    }
}
