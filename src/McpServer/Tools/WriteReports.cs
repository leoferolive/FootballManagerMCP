using System.Text.Json;
using ModelContextProtocol;

namespace McpServer.Tools;

/// <summary>
/// What a write tool that runs several steps (set_tactic, set_training, scout_team, offer_trials, end_trials) tells
/// the client when some of them didn't go through. The API answers 200 with the full step report either way; the
/// status of the tool result is decided here, from the report's counts:
/// <list type="bullet">
/// <item>nothing failed or unknown: the report is returned as it is;</item>
/// <item>some steps are unknown (sent, but the game stopped answering or didn't show them): whether they took isn't
/// known, so it is never an error, and the text starts with a "Not confirmed:" line telling to check the game;</item>
/// <item>some steps done and some failed: a successful result whose text starts with a "Partially applied:" line, so a
/// client that only looks at <c>isError</c> still gets the report (what was written stays written);</item>
/// <item>steps failed and none was done, none unknown: nothing changed in the game, so the result is an error
/// (<c>isError: true</c>) with the whole report, as "Nothing was applied" for a write, or "The plan can't be applied"
/// for a dry run (or a plan that only ever had steps planned).</item>
/// </list>
/// </summary>
public static class WriteReports
{
    /// <summary>The sentence the multi-step write tools add to their descriptions.</summary>
    public const string ResultNote = "The answer starts with a summary of the steps (counts of Done, Failed, Unknown and " +
                                     "Skipped; for players, NotSent: those not tried after a stop, which isn't the skipped " +
                                     "list of players left out when planning). When some failed but others were written, the text " +
                                     "begins with \"Partially applied:\" and the result is still a success: what is " +
                                     "marked Done stays in the game. When the game stopped answering or didn't show a " +
                                     "step (Unknown), the text begins with \"Not confirmed:\": check the game before " +
                                     "repeating anything. When steps failed and none was done, or a dry run's plan " +
                                     "can't be applied, the result is an error carrying the full report.";

    /// <summary>
    /// Returns the body of a successful response, with the line telling what happened in front when it reports failed
    /// or unknown steps. <paramref name="checkWith"/> names the read tools that show what the game holds. Any
    /// non-success status throws like <see cref="HttpResponseExtensions.ReadContentOrError"/>.
    /// </summary>
    public static async Task<string> ReadWriteReportOrError(
        this HttpResponseMessage response, string checkWith, CancellationToken cancellationToken = default)
    {
        var content = await response.ReadContentOrError(cancellationToken);

        if (!TryReadCounts(content, out var counts))
        {
            return content;
        }

        var summary = counts.Summary;

        if (counts.Unknown > 0)
        {
            return $"Not confirmed: {summary}. The game didn't confirm every step, so each one marked Unknown may or may not be " +
                   $"applied: check with {checkWith} before trying again. Report:\n{content}";
        }

        if (counts.Failed == 0)
        {
            return content;
        }

        if (counts.Done > 0)
        {
            return $"Partially applied: {summary}. What is marked Done was written to the game; the rest wasn't. Report:\n{content}";
        }

        throw new McpException(counts.Applied && counts.Planned == 0
            ? $"Nothing was applied: {summary}. Report:\n{content}"
            : $"The plan can't be applied: {summary}. Nothing was written. Report:\n{content}");
    }

    // A body without counts (an older API, say) is no reason to fail the call: it is returned as it came.
    private static bool TryReadCounts(string content, out Counts counts)
    {
        counts = default;

        try
        {
            using var document = JsonDocument.Parse(content);
            var root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("counts", out var element)
                || element.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            counts = new Counts(
                ReadInt(element, "planned"), ReadInt(element, "done"), ReadInt(element, "failed"), ReadInt(element, "unknown"),
                ReadInt(element, "skipped"), ReadInt(element, "notSent"), ReadInt(element, "unchanged"),
                root.TryGetProperty("applied", out var applied) && applied.ValueKind == JsonValueKind.True,
                root.TryGetProperty("summary", out var text) && text.ValueKind == JsonValueKind.String ? text.GetString() : null);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static int ReadInt(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
            ? number
            : 0;
    }

    private readonly record struct Counts(
        int Planned, int Done, int Failed, int Unknown, int Skipped, int NotSent, int Unchanged, bool Applied, string? Text)
    {
        // The report's own summary line; built from the numbers when the body has counts but no summary.
        public string Summary => !string.IsNullOrWhiteSpace(Text) ? Text : Describe();

        private string Describe()
        {
            var parts = new List<string>();

            void Add(int count, string state)
            {
                if (count > 0)
                {
                    parts.Add($"{count} {state}");
                }
            }

            Add(Planned, "Planned");
            Add(Done, "Done");
            Add(Failed, "Failed");
            Add(Unknown, "Unknown");
            Add(Skipped, "Skipped");
            Add(Unchanged, "Unchanged");
            Add(NotSent, "NotSent");

            return parts.Count == 0 ? "No steps" : string.Join(", ", parts);
        }
    }
}
