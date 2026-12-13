using System.Text.Json;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos;
using FootballManager.Infrastructure.Dtos.Tactics;

namespace FootballManager.Infrastructure.Clients;

// How many of the eleven places of the active tactic's selection hold a player: one list read of the slot's player record
// and its id (the cheapest of the tactic reads; no effectiveness, which FM27 27.2.0 doesn't send anyway, see #154).
internal sealed class LineupBridgeClient(GameBridge bridge) : ILineupGameClient
{
    private const int Size = 11;

    // An empty slot's player id runs through an empty record, which the game never answers: the plugin waits its whole
    // answer timeout for it. Kept well under the caller's own limit (3 s), so an empty selection still comes back in time.
    private const int AnswerTimeoutMs = 1500;

    public async Task<int?> CountSelectedAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var list = await bridge.GetListAsync<BridgeLineupSlotDto>(
                BridgeQuery.OnActiveTactic()
                    .Context(TacticConstants.InPossession, true)
                    .Each(TacticConstants.TeamSelectionIndex, 0, Size - 1)
                    .AnswerTimeout(AnswerTimeoutMs)
                    .Props([TacticConstants.LineupPlayer, TacticConstants.LineupPlayerId]),
                cancellationToken,
                gapsExpected: true);

            return Count(list.Items);
        }
        catch (Exception exception) when (exception is GameUnavailableException or GameIncompatibleException or GameRejectedException
                                          || exception is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    // Null unless every place is known: filled (an id), or empty (the game answered the slot's player as no record, its id
    // then never coming). A place answered neither way is unknown, not empty, so "empty" is never guessed.
    internal static int? Count(IReadOnlyList<BridgeRecordDto<BridgeLineupSlotDto>> items)
    {
        if (items.Count < Size)
        {
            return null;
        }

        var selected = 0;

        foreach (var item in items)
        {
            if (Answered(item, TacticConstants.LineupPlayerId) && item.Values.PlayerId is > 0)
            {
                selected++;
            }
            else if (!(Answered(item, TacticConstants.LineupPlayer) && item.Values.Player.ValueKind != JsonValueKind.Undefined
                       && StatusBridgeClient.NoFixture(item.Values.Player)))
            {
                return null;
            }
        }

        return selected;
    }

    private static bool Answered(BridgeRecordDto<BridgeLineupSlotDto> item, string path)
    {
        return item.Pending?.Contains(path) != true && item.Errors?.ContainsKey(path) != true;
    }
}
