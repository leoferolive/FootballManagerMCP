using FootballManager.Application.Exceptions;
using FootballManager.Infrastructure.Dtos;
using FootballManager.Infrastructure.Dtos.Players;

namespace FootballManager.Infrastructure.Clients;

// While the game processes (the Continue button in "Processing"), a list read can come back 200 with its rows empty: no
// name, no id, no values. Those aren't players, so they never reach an answer. A few lost is said in a warning; when the
// game is busy, or most of the rows are empty, the whole read fails with a message to ask again when the game is idle.
internal static class ListIdentity
{
    public static bool Lacks(BridgeRecordDto<BridgePlayerDto> item) =>
        string.IsNullOrWhiteSpace(item.Values.Name) && item.Values.Id is null;

    /// <param name="what">What the rows are, for the message ("players of the squad").</param>
    /// <param name="tolerateSome">False when one empty row spoils the answer (a peer pool read): any makes it fail.</param>
    /// <returns>The rows with an identity, and how many were left out.</returns>
    public static async Task<(List<BridgeRecordDto<BridgePlayerDto>> Kept, int Dropped)> RequireAsync(
        GameBridge bridge, IReadOnlyList<BridgeRecordDto<BridgePlayerDto>> items, string what, bool tolerateSome,
        CancellationToken cancellationToken)
    {
        var kept = items.Where(item => !Lacks(item)).ToList();
        var dropped = items.Count - kept.Count;

        if (dropped == 0)
        {
            return (kept, 0);
        }

        // Only now, on the anomaly, is the game asked what it is doing.
        var busy = await bridge.BusyMessageAsync(cancellationToken);

        if (busy is not null)
        {
            throw new GameUnavailableException($"The game sent {dropped} of {items.Count} {what} without a name or id. {busy}");
        }

        if (!tolerateSome || kept.Count == 0 || dropped * 2 >= items.Count)
        {
            throw new GameUnavailableException(
                $"The game sent {dropped} of {items.Count} {what} without a name or id, so the answer can't be trusted "
                + "(it may be busy processing). Ask again when it is idle.");
        }

        return (kept, dropped);
    }
}
