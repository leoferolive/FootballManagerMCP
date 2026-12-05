using ModelContextProtocol;

namespace McpServer.Tools;

public static class HttpResponseExtensions
{
    /// <summary>
    /// Returns the body of a successful response. Any other status throws <see cref="McpException"/>, which the SDK
    /// reports to the client as a tool result with <c>isError: true</c> carrying exactly this message.
    /// </summary>
    public static async Task<string> ReadContentOrError(this HttpResponseMessage response, CancellationToken cancellationToken = default)
    {
        var content = await response.Content.ReadAsStringAsync(cancellationToken);

        if (response.IsSuccessStatusCode)
        {
            // An empty success body (e.g. 204) becomes "{}" so the text is valid JSON. For a tool with an output schema
            // that would be structuredContent {} without the required properties; no endpoint with a schema answers
            // an empty body, and the API's contract is a JSON object for each of them.
            return string.IsNullOrWhiteSpace(content) ? "{}" : content;
        }

        throw new McpException(ProblemFormatter.Describe(response.StatusCode, content));
    }
}
