namespace McpServer;

/// <summary>
/// Where the MCP server finds the Football Manager API. The API's port is configurable (ASPNETCORE_URLS, the Docker
/// port mapping), so the address can't be fixed in code.
/// </summary>
public static class ApiEndpoint
{
    /// <summary>The environment variable (or configuration key) that overrides the address.</summary>
    public const string SettingName = "MCPFM_API_URL";

    /// <summary>The port the release's Iniciar-API.cmd, launchSettings.json and docker-compose.yml all use.</summary>
    public const string DefaultUrl = "http://localhost:5120";

    /// <summary>
    /// Turns the configured value into the API's base address. Blank or missing means the default. Anything that
    /// isn't an absolute http(s) URL throws, naming the setting: failing at start-up beats every tool call failing
    /// later with a connection error that points nowhere.
    /// </summary>
    public static Uri Resolve(string? configured)
    {
        var value = string.IsNullOrWhiteSpace(configured) ? DefaultUrl : configured.Trim();

        // Only scheme://host:port: every route the tools call is absolute ("/api/v1/..."), which would silently drop
        // any path, and a query, fragment or user info has no meaning here.
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https")
            || uri.AbsolutePath != "/"
            || uri.Query.Length > 0
            || uri.Fragment.Length > 0
            || uri.UserInfo.Length > 0)
        {
            throw new InvalidOperationException(
                $"{SettingName} must be an http or https URL with only scheme://host:port, no path, such as {DefaultUrl}, but it is '{value}'.");
        }

        return uri;
    }
}
