using FootballManager.Application.Exceptions;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos;
using FootballManager.Infrastructure.Dtos.Players;

namespace FootballManager.Infrastructure.Clients;

// While the game processes (the Continue button in "Processing"), a list read can come back 200 with rows that carry
// little or nothing: seen live, rows with a UniqueId but no Name (and an empty contract). A row is an anomaly when its
// name is missing, blank, or listed among the paths the game didn't answer or rejected. Only then is the game asked what
// it is doing: busy fails the read with a message to ask again when it is idle; otherwise the rows that still have an
// id are kept under the label "player {id}" with a warning, the ones with neither are left out, and when half or more
// are anomalies the read fails as untrustworthy.
internal static class ListIdentity
{
    public static bool NameMissing(BridgeRecordDto<BridgePlayerDto> item) =>
        string.IsNullOrWhiteSpace(item.Values.Name)
        || item.Pending?.Contains(GameConstants.Name) == true
        || item.Errors?.ContainsKey(GameConstants.Name) == true;

    /// <summary>The rows to go on with, how many were left out, and the ids of those kept under a label for lack of a name.</summary>
    internal sealed record Outcome(List<BridgeRecordDto<BridgePlayerDto>> Kept, int Dropped, List<int> Labelled);

    /// <param name="what">What the rows are, for the message ("players of the squad").</param>
    /// <param name="tolerateSome">False when one anomalous row spoils the answer (a peer pool read): any makes it fail.</param>
    public static async Task<Outcome> RequireAsync(
        GameBridge bridge, IReadOnlyList<BridgeRecordDto<BridgePlayerDto>> items, string what, bool tolerateSome,
        CancellationToken cancellationToken)
    {
        var anomalies = items.Count(NameMissing);

        if (anomalies == 0)
        {
            return new Outcome([.. items], 0, []);
        }

        // Only now, on the anomaly, is the game asked what it is doing.
        var busy = await bridge.BusyMessageAsync(cancellationToken);

        if (busy is not null)
        {
            throw new GameUnavailableException($"The game sent {anomalies} of {items.Count} {what} without a name. {busy}");
        }

        if (!tolerateSome || anomalies * 2 >= items.Count)
        {
            throw new GameUnavailableException(
                $"The game sent {anomalies} of {items.Count} {what} without a name, so the answer can't be trusted "
                + "(it may be busy processing). Ask again when it is idle.");
        }

        var kept = new List<BridgeRecordDto<BridgePlayerDto>>();
        var labelled = new List<int>();

        foreach (var item in items)
        {
            if (!NameMissing(item))
            {
                kept.Add(item);
            }
            else if (item.Values.Id is { } id)
            {
                // A real player whose name didn't arrive: his id says who, and the answer says the name is missing.
                item.Values.Name = $"player {id}";
                kept.Add(item);
                labelled.Add(id);
            }
        }

        return new Outcome(kept, items.Count - kept.Count, labelled);
    }
}
