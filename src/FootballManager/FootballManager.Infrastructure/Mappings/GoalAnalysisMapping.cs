using FootballManager.Domain.Teams;
using FootballManager.Infrastructure.Dtos.Teams;

namespace FootballManager.Infrastructure.Mappings;

// The team report's goal analysis as the domain's: counts keyed by the game's identifiers (property names, trimmed of
// prefixes that only repeat the topic), goal times in match order, and what the game only labels with display text (shot and
// assist types) as label and count, never as a key.
internal static class GoalAnalysisMapping
{
    private static readonly (string Key, string Label)[] Periods =
    [
        ("OneToFifteenMinutes", "1-15"), ("SixteenToThirtyMinutes", "16-30"), ("ThirtyOneToFortyFiveMinutes", "31-45"),
        ("FortySixToSixtyMinutes", "46-60"), ("SixtyOneToSeventyFiveMinutes", "61-75"),
        ("SeventySixToNinetyMinutes", "76-90"), ("NinetyPlusMinutes", "90+")
    ];

    private const string LocationPrefix = "Location";
    private const string AssistLocationPrefix = "AssistLocation";

    /// <summary>
    /// What the game writes where it has nothing to say ("no data available", in its display language): the same sentence in
    /// every analysis without data, where a finding is specific to one analysis. So a sentence found in more than one of a team's
    /// analyses is that placeholder, whatever the language. (An analysis whose own counts are all zero is also known to
    /// have no data: see <see cref="Pattern"/>.)
    /// </summary>
    public static IReadOnlySet<string> Placeholders(params IEnumerable<string>?[] summaries)
    {
        return summaries
            .SelectMany(summary => (summary ?? []).Select(Clean).Where(note => note.Length > 0).Distinct())
            .GroupBy(note => note)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToHashSet();
    }

    /// <param name="answered">False when the game left some of the analysis unanswered: zero counts then mean missing, not "no data", so no summary is dropped for them.</param>
    /// <param name="placeholders">The team's placeholder sentences (<see cref="Placeholders"/>), left out of the notes.</param>
    public static GoalPattern Pattern(
        BridgeGoalDataDto? goals,
        BridgeAssistDataDto? assists,
        Dictionary<string, double>? positions = null,
        IReadOnlySet<string>? placeholders = null,
        bool answered = true)
    {
        var pattern = new GoalPattern
        {
            ByMinute = Periods
                .Where(period => goals?.GoalTimes?.ContainsKey(period.Key) == true)
                .ToDictionary(period => period.Label, period => Count(goals!.GoalTimes![period.Key].DisplayValue)),
            ByShotLocation = (goals?.ShotLocationPitch ?? [])
                .ToDictionary(pair => Trim(pair.Key, LocationPrefix), pair => Count(pair.Value.SubjectStatValue)),
            ByShotType = Labelled(goals?.ShotTypeList),
            ByScorerPosition = (positions ?? []).ToDictionary(pair => pair.Key, pair => Count(pair.Value)),
            AssistsByLocation = (assists?.AssistLocations ?? [])
                .ToDictionary(pair => Trim(pair.Key, AssistLocationPrefix), pair => Count(pair.Value)),
            AssistsByType = Labelled(assists?.AssistTypeDataList)
        };

        // A part whose counts are all zero has no data, and its summary is then the game's placeholder: left out by the
        // structure, whatever the language. The rest go through the placeholders found across the analyses.
        var goalsHaveData = !answered || pattern.ByMinute.Values.Concat(pattern.ByShotLocation.Values).Any(count => count > 0);
        var assistsHaveData = !answered || pattern.AssistsByLocation.Values.Any(count => count > 0);

        pattern.Notes = Notes(
            [.. goalsHaveData ? goals?.SummaryStrings ?? [] : [], .. assistsHaveData ? assists?.SummaryStrings ?? [] : []], placeholders);

        return pattern;
    }

    public static List<SetPieceNote> SetPieces(List<BridgeSetPieceGraphDto>? graphs)
    {
        return (graphs ?? [])
            .Select(graph => new SetPieceNote
            {
                Topic = graph.GraphType ?? string.Empty,
                Note = Clean(graph.ObservationData?.PerformanceSummaryExtended ?? graph.ObservationData?.PerformanceSummary)
            })
            .Where(note => note.Note.Length > 0)
            .ToList();
    }

    private static List<LabelledCount> Labelled(List<BridgeLabelCountDto>? rows)
    {
        return (rows ?? [])
            .Where(row => !string.IsNullOrWhiteSpace(row.DisplayValue))
            .GroupBy(row => row.DisplayValue!)
            .Select(group => new LabelledCount { Label = group.Key, Value = group.Sum(row => Count(row.PropertyValue)) })
            .OrderByDescending(entry => entry.Value)
            .ToList();
    }

    private static List<string> Notes(IEnumerable<string> notes, IReadOnlySet<string>? placeholders)
    {
        return notes.Select(Clean).Where(note => note.Length > 0 && placeholders?.Contains(note) != true).Distinct().ToList();
    }

    // The game breaks its findings into paragraphs; one line reads better.
    private static string Clean(string? text)
    {
        return string.Join(' ', (text ?? string.Empty).Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    private static int Count(double? value)
    {
        return (int)Math.Round(value ?? 0);
    }

    private static string Trim(string name, string prefix)
    {
        return name.StartsWith(prefix, StringComparison.Ordinal) && name.Length > prefix.Length ? name[prefix.Length..] : name;
    }
}
