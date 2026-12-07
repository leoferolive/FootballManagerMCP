using FootballManager.Application.Exceptions;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos;
using FootballManager.Infrastructure.Dtos.Matches;
using FootballManager.Infrastructure.Dtos.Players;

namespace FootballManager.Infrastructure.Clients;

// While the game processes (the Continue button in "Processing"), a list read can come back 200 with rows that carry
// little or nothing: seen live, rows with a UniqueId but no Name (and an empty contract). A row is an anomaly when its
// name is missing, blank, or listed among the paths the game didn't answer or rejected. Only then is the game asked what
// it is doing: busy fails the read with a message to ask again when it is idle; otherwise the rows that still have an
// id are kept under the label "player {id}" with a warning, the ones with neither are left out, and when half or more
// are anomalies the read fails as untrustworthy. The same rule serves the other lists (teams, scouted players, focuses,
// messages, competitions, fixtures...), each with the field that says which row it is.
internal static class ListIdentity
{
    public static bool NameMissing(BridgeRecordDto<BridgePlayerDto> item) =>
        string.IsNullOrWhiteSpace(item.Values.Name)
        || item.Pending?.Contains(GameConstants.Name) == true
        || item.Errors?.ContainsKey(GameConstants.Name) == true;

    /// <summary>The rows to go on with, how many were left out, and the ids of those kept under a label for lack of a name.</summary>
    internal sealed record Outcome(List<BridgeRecordDto<BridgePlayerDto>> Kept, int Dropped, List<int> Labelled);

    /// <summary>The same for rows of any list: the labelled ones by the identity their label was made from.</summary>
    internal sealed record Outcome<TRow>(List<TRow> Kept, int Dropped, List<string> Labelled);

    /// <summary>A value missing, blank, or listed among the paths the game didn't answer or rejected.</summary>
    public static bool Missing<TValues>(BridgeRecordDto<TValues> item, string? value, string path) where TValues : new() =>
        string.IsNullOrWhiteSpace(value)
        || item.Pending?.Contains(path) == true
        || item.Errors?.ContainsKey(path) == true;

    /// <summary>
    /// A fixture row with no date, no competition and no team names: nothing says which match it is. A fixture still to be
    /// arranged has no date, but it has a competition and its teams.
    /// </summary>
    public static bool FixtureBlank(BridgeRecordDto<BridgeFixtureDto> item) =>
        string.IsNullOrWhiteSpace(item.Values.Date) && string.IsNullOrWhiteSpace(item.Values.Competition)
        && string.IsNullOrWhiteSpace(item.Values.HomeTeamName) && string.IsNullOrWhiteSpace(item.Values.AwayTeamName);

    /// <summary>The warnings for an outcome, naming what the rows are ("player", "message"); empty when all was well.</summary>
    public static List<string> Warnings<TRow>(Outcome<TRow> outcome, string noun)
    {
        var warnings = new List<string>();

        if (outcome.Labelled.Count > 0)
        {
            warnings.Add(
                $"The game didn't send the name of {noun} {string.Join(", ", outcome.Labelled)} (it may be busy), so only the id is given and the rest of the row may be empty. Ask again in a moment.");
        }

        if (outcome.Dropped > 0)
        {
            warnings.Add($"The game sent {outcome.Dropped} {noun}(s) without a name or id, so they're left out. Ask again in a moment.");
        }

        return warnings;
    }

    /// <summary>
    /// For a list of records with a name (and maybe an id): the rows to go on with, as <see cref="RequireRowsAsync"/> decides.
    /// A row's name is set to "{label} {id}" when it has an id but no name. The list itself is left as it was (a caller that
    /// reaches rows by their place keeps the places); only the outcome says what was left out.
    /// </summary>
    public static Task<Outcome<BridgeRecordDto<TValues>>> RequireNamedAsync<TValues>(
        GameBridge bridge, IReadOnlyList<BridgeRecordDto<TValues>> items, string what, bool tolerateSome, string namePath,
        Func<TValues, string?> name, Action<TValues, string> setName, Func<TValues, int?> id, string label,
        CancellationToken cancellationToken, string missing = "a name") where TValues : new()
    {
        return RequireRowsAsync(
            bridge, items, what, tolerateSome,
            item => Missing(item, name(item.Values), namePath),
            item =>
            {
                if (id(item.Values) is not { } value)
                {
                    return null;
                }

                setName(item.Values, $"{label} {value}");
                return value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            },
            cancellationToken,
            missing);
    }

    /// <param name="what">What the rows are, for the message ("players of the squad").</param>
    /// <param name="tolerateSome">False when one anomalous row spoils the answer (a peer pool read): any makes it fail.</param>
    /// <param name="anomalous">Whether a row is one the game left empty.</param>
    /// <param name="recover">For an anomalous row, gives it a label from its id and returns the id; null when it has none (the row is left out).</param>
    /// <param name="missing">What the anomalous rows lack, for the message.</param>
    public static async Task<Outcome<TRow>> RequireRowsAsync<TRow>(
        GameBridge bridge, IReadOnlyList<TRow> items, string what, bool tolerateSome, Func<TRow, bool> anomalous,
        Func<TRow, string?> recover, CancellationToken cancellationToken, string missing = "a name")
    {
        var anomalies = items.Count(anomalous);

        if (anomalies == 0)
        {
            return new Outcome<TRow>([.. items], 0, []);
        }

        // Only now, on the anomaly, is the game asked what it is doing.
        var busy = await bridge.BusyMessageAsync(cancellationToken);

        if (busy is not null)
        {
            throw new GameUnavailableException($"The game sent {anomalies} of {items.Count} {what} without {missing}. {busy}");
        }

        if (!tolerateSome || anomalies * 2 >= items.Count)
        {
            throw new GameUnavailableException(
                $"The game sent {anomalies} of {items.Count} {what} without {missing}, so the answer can't be trusted "
                + "(it may be busy processing). Ask again when it is idle.");
        }

        var kept = new List<TRow>();
        var labelled = new List<string>();

        foreach (var item in items)
        {
            if (!anomalous(item))
            {
                kept.Add(item);
            }
            else if (recover(item) is { } identity)
            {
                // A real row whose name didn't arrive: its id says which, and the answer says the name is missing.
                kept.Add(item);
                labelled.Add(identity);
            }
        }

        return new Outcome<TRow>(kept, items.Count - kept.Count, labelled);
    }

    /// <param name="what">What the rows are, for the message ("players of the squad").</param>
    /// <param name="tolerateSome">False when one anomalous row spoils the answer (a peer pool read): any makes it fail.</param>
    public static async Task<Outcome> RequireAsync(
        GameBridge bridge, IReadOnlyList<BridgeRecordDto<BridgePlayerDto>> items, string what, bool tolerateSome,
        CancellationToken cancellationToken)
    {
        var outcome = await RequireRowsAsync(
            bridge, items, what, tolerateSome, NameMissing,
            item =>
            {
                if (item.Values.Id is not { } id)
                {
                    return null;
                }

                item.Values.Name = $"player {id}";
                return id.ToString(System.Globalization.CultureInfo.InvariantCulture);
            },
            cancellationToken);

        return new Outcome(
            outcome.Kept, outcome.Dropped, [.. outcome.Labelled.Select(id => int.Parse(id, System.Globalization.CultureInfo.InvariantCulture))]);
    }
}
