using System.Net;
using System.Text;
using System.Text.Json;

namespace McpServer.Tools;

/// <summary>
/// Turns an API error response into the one short sentence the model needs to react: no <c>type</c> URL, no
/// <c>traceId</c> (except on a 500, where it is the only thing to look up in the API log) and never invalid JSON.
/// </summary>
public static class ProblemFormatter
{
    private const int MaxTextLength = 500;

    // A bare 404 means the route doesn't exist: an API older than this MCP server answers like that.
    private const string NoDetailNotFound = "The API answered 404 NotFound with no detail. The API may be older than " +
                                            "this MCP server (a route is missing): update and restart it.";

    public static string Describe(HttpStatusCode statusCode, string? content)
    {
        var problem = ParseProblem(content);

        if (problem is null)
        {
            return DescribeText(statusCode, content);
        }

        return statusCode switch
        {
            HttpStatusCode.BadRequest => DescribeBadRequest(problem),
            HttpStatusCode.NotFound => problem.Detail ?? NoDetailNotFound,
            HttpStatusCode.InternalServerError => DescribeServerError(problem),
            _ => Join(problem.Title, problem.Detail) ?? $"The API answered {(int)statusCode} {statusCode}."
        };
    }

    private static string DescribeBadRequest(Problem problem)
    {
        var fields = problem.Errors.Count > 0
            ? string.Join("; ", problem.Errors.Select(error => $"{error.Key}: {string.Join(" ", error.Value)}"))
            : problem.Detail ?? problem.Title;

        return string.IsNullOrWhiteSpace(fields) ? "Invalid parameters." : $"Invalid parameters - {fields}";
    }

    private static string DescribeServerError(Problem problem)
    {
        var trace = string.IsNullOrWhiteSpace(problem.TraceId) ? "" : $" (traceId {problem.TraceId})";
        return $"Internal error in the API{trace}; see the API log.";
    }

    // Not a JSON object (a proxy, or Kestrel itself, answering in plain text or HTML): quote the start of it.
    private static string DescribeText(HttpStatusCode statusCode, string? content)
    {
        var prefix = $"The API answered {(int)statusCode} {statusCode}";

        if (string.IsNullOrWhiteSpace(content))
        {
            return statusCode == HttpStatusCode.NotFound ? NoDetailNotFound : $"{prefix} with no detail.";
        }

        var text = content.Trim();
        if (text.Length > MaxTextLength)
        {
            // Don't cut a surrogate pair (an emoji, say) in half.
            var length = char.IsHighSurrogate(text[MaxTextLength - 1]) ? MaxTextLength - 1 : MaxTextLength;
            text = text[..length] + "...";
        }

        return $"{prefix}: {text}";
    }

    private static string? Join(string? title, string? detail)
    {
        if (string.IsNullOrWhiteSpace(detail))
        {
            return string.IsNullOrWhiteSpace(title) ? null : title;
        }

        return string.IsNullOrWhiteSpace(title) ? detail : $"{title} {detail}";
    }

    private static Problem? ParseProblem(string? content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(content);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var root = document.RootElement;
            return new Problem(ReadString(root, "title"), ReadString(root, "detail"), ReadString(root, "traceId"), ReadErrors(root));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? ReadString(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }

    private static Dictionary<string, string[]> ReadErrors(JsonElement root)
    {
        var errors = new Dictionary<string, string[]>();

        if (!root.TryGetProperty("errors", out var element) || element.ValueKind != JsonValueKind.Object)
        {
            return errors;
        }

        foreach (var field in element.EnumerateObject())
        {
            errors[field.Name] = field.Value.ValueKind == JsonValueKind.Array
                ? field.Value.EnumerateArray().Where(m => m.ValueKind == JsonValueKind.String).Select(m => m.GetString()!).ToArray()
                : [field.Value.ToString()];
        }

        return errors;
    }

    private sealed record Problem(string? Title, string? Detail, string? TraceId, Dictionary<string, string[]> Errors);
}
