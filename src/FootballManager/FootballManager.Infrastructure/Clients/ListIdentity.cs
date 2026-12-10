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

    /// <summary>
    /// What makes a fixture row an anomaly in a whole list: it is blank, or it has no date while the game says it didn't
    /// answer or rejected the date, or most of the list has no date (a season is not mostly unscheduled: the game was
    /// still filling the list in). A lone undated fixture with a competition and teams is one still to be arranged.
    /// </summary>
    public static Func<BridgeRecordDto<BridgeFixtureDto>, bool> FixtureAnomaly(IReadOnlyList<BridgeRecordDto<BridgeFixtureDto>> items)
    {
        var mostUndated = MostUndated(items);

        return item => FixtureBlank(item)
            || (!item.Values.HasDate
                && (mostUndated
                    || item.Pending?.Contains(MatchConstants.Date) == true
                    || item.Errors?.ContainsKey(MatchConstants.Date) == true));
    }

    // Only a list long enough to be a season says anything by its share: a short one (a club's thin or pre-season list) may
    // all be still to be arranged.
    private const int SeasonSizedFixtureList = 6;

    private static bool MostUndated(IReadOnlyList<BridgeRecordDto<BridgeFixtureDto>> items) =>
        items.Count >= SeasonSizedFixtureList && items.Count(item => !item.Values.HasDate) * 2 > items.Count;

    /// <summary>What the anomalous fixtures lack, for the message: only the date when none is blank.</summary>
    public static string FixtureMissing(IReadOnlyList<BridgeRecordDto<BridgeFixtureDto>> items) =>
        items.Any(FixtureBlank) ? "a date, a competition or teams" : "a date";

    /// <summary>
    /// The warnings for an outcome, naming what the rows are ("player", "message"), what the dropped ones lacked and what
    /// the labelled ones were named by; empty when all was well. <paramref name="forCaller"/> adds the advice to ask again,
    /// which a log line has no use for.
    /// </summary>
    public static List<string> Warnings<TRow>(
        Outcome<TRow> outcome, string noun, string missing = "a name or id", string by = "id", bool forCaller = true) =>
        Warnings(outcome.Labelled, outcome.Dropped, noun, missing, by, forCaller);

    public static List<string> Warnings(
        IReadOnlyCollection<object> labelled, int dropped, string noun, string missing = "a name or id", string by = "id", bool forCaller = true)
    {
        var warnings = new List<string>();
        var again = forCaller ? " Ask again in a moment." : "";

        if (labelled.Count > 0)
        {
            warnings.Add(
                $"The game didn't send the name of {noun} {string.Join(", ", labelled)} (it may be busy), so only the {by} is given and the rest of the row may be empty.{again}");
        }

        if (dropped > 0)
        {
            warnings.Add($"The game sent {dropped} {noun}(s) without {missing}, so they're left out.{again}");
        }

        return warnings;
    }

    /// <summary>Logs what an outcome left out or labelled, for a read that has no warnings channel.</summary>
    public static void Log<TRow>(
        GameBridge bridge, Outcome<TRow> outcome, string noun, string missing = "a name or id", string by = "id")
    {
        foreach (var warning in Warnings(outcome, noun, missing, by, forCaller: false))
        {
            bridge.Warn(warning);
        }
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

        // Only now, on the anomaly, is the game asked what it is doing (once for all the lists a read fans out over).
        var busy = await bridge.BusyMessageAsync(cancellationToken);

        if (busy is not null)
        {
            throw new GameUnavailableException($"The game sent {anomalies} of {items.Count} {what} without {missing}. {busy}");
        }

        string Untrusted() =>
            $"The game sent {anomalies} of {items.Count} {what} without {missing}, so the answer can't be trusted "
            + "(it may be busy processing). Ask again when it is idle.";

        if (!tolerateSome)
        {
            throw new GameUnavailableException(Untrusted());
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

        // Rows the id names don't count against the answer (lists of a few rows would fail for one): only those with
        // nothing to go by do, and half or more of them make the answer untrustworthy.
        var unrecoverable = items.Count - kept.Count;

        if (unrecoverable * 2 >= items.Count)
        {
            throw new GameUnavailableException(Untrusted());
        }

        return new Outcome<TRow>(kept, unrecoverable, labelled);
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
