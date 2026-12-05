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
            return string.IsNullOrWhiteSpace(content) ? "{}" : content;
        }

        throw new McpException(ProblemFormatter.Describe(response.StatusCode, content));
    }
}
