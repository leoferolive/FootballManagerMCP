using System.Text.Json;
using ModelContextProtocol;

namespace McpServer.Tools;

/// <summary>
/// What a write tool that runs several steps (set_tactic, set_training, scout_team, offer_trials, end_trials) tells
/// the client when some of them failed. The API answers 200 with the full step report either way; the status of the
/// tool result is decided here, from the report's counts:
/// <list type="bullet">
/// <item>nothing failed: the report is returned as it is;</item>
/// <item>some steps done and some failed: a successful result whose text starts with a "Partially applied:" line, so a
/// client that only looks at <c>isError</c> still gets the report (what was written stays written), and the model
/// can't miss the failure further down;</item>
/// <item>steps failed and none was done: nothing changed in the game, so the result is an error (<c>isError: true</c>)
/// carrying the same line and the whole report.</item>
/// </list>
/// </summary>
public static class WriteReports
{
    /// <summary>The sentence the multi-step write tools add to their descriptions.</summary>
    public const string ResultNote = "The answer starts with a summary of the steps (counts of Done, Failed and Skipped). " +
                                     "When some failed but others were written, the text begins with \"Partially applied:\" " +
                                     "and the result is still a success: what is marked Done stays in the game. When " +
                                     "steps failed and none was done, the result is an error carrying the full report.";

    /// <summary>
    /// Returns the body of a successful response, with the partial-write line in front when it reports failed steps.
    /// Any non-success status throws like <see cref="HttpResponseExtensions.ReadContentOrError"/>.
    /// </summary>
    public static async Task<string> ReadWriteReportOrError(this HttpResponseMessage response, CancellationToken cancellationToken = default)
    {
        var content = await response.ReadContentOrError(cancellationToken);
        var (summary, done, failed) = ReadCounts(content);

        if (failed == 0)
        {
            return content;
        }

        if (done == 0)
        {
            throw new McpException($"Nothing was applied: {summary}. Report:\n{content}");
        }

        return $"Partially applied: {summary}. What is marked Done was written to the game; the rest wasn't. Report:\n{content}";
    }

    // A body without counts (an older API, say) is no reason to fail the call: it is returned as it came.
    private static (string Summary, int Done, int Failed) ReadCounts(string content)
    {
        try
        {
            using var document = JsonDocument.Parse(content);

            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("counts", out var counts)
                || counts.ValueKind != JsonValueKind.Object)
            {
                return ("", 0, 0);
            }

            var summary = document.RootElement.TryGetProperty("summary", out var text) && text.ValueKind == JsonValueKind.String
                ? text.GetString() ?? ""
                : "";

            return (summary, ReadInt(counts, "done"), ReadInt(counts, "failed"));
        }
        catch (JsonException)
        {
            return ("", 0, 0);
        }
    }

    private static int ReadInt(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out var value) && value.TryGetInt32(out var number) ? number : 0;
    }
}
