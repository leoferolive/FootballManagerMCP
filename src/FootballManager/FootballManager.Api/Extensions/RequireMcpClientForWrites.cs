namespace FootballManager.Api.Extensions;

/// <summary>
/// Lets a request that may change something (any method other than GET, HEAD and OPTIONS) through only if it carries the MCP server's own header. The API has no CORS,
/// so a web page on another origin can't add a header like this one; and the MCP server always sends it. That keeps a
/// page open in the browser from writing to the game through the API (the plugin's own write header, which the API
/// adds on every write it forwards, would otherwise be no obstacle). Reads pass: they don't change the game.
/// </summary>
public sealed class RequireMcpClientForWrites(RequestDelegate next)
{
    /// <summary>The header every write must carry, and the value the MCP server sends.</summary>
    public const string HeaderName = "X-MCPFM-Client";

    public const string HeaderValue = "mcp";

    public async Task InvokeAsync(HttpContext context)
    {
        var method = context.Request.Method;
        var isRead = HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method);

        if (!isRead && context.Request.Headers[HeaderName] != HeaderValue)
        {
            await Results.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "Writes to this API are only accepted from the MCP server.",
                detail: $"Send the header '{HeaderName}: {HeaderValue}' with every request other than GET, HEAD and OPTIONS. " +
                        "It keeps web pages from changing your game through the API.").ExecuteAsync(context);
            return;
        }

        await next(context);
    }
}
