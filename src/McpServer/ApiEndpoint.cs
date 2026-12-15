namespace McpServer;

/// <summary>
/// Where the MCP server finds the Football Manager API. The API's port is configurable (ASPNETCORE_URLS, the Docker
/// port mapping), so the address can't be fixed in code.
/// </summary>
public static class ApiEndpoint
{
    /// <summary>The environment variable (or configuration key) that overrides the address.</summary>
    public const string SettingName = "MCPFM_API_URL";

    /// <summary>
    /// Optional second API that serves only the career-notes tools (one central notes server for several games). Unset: the
    /// notes tools use MCPFM_API_URL. Same format and validation as that setting.
    /// </summary>
    public const string NotesSettingName = "MCPFM_NOTES_API_URL";

    /// <summary>The port the release's Iniciar-API.cmd, launchSettings.json and docker-compose.yml all use.</summary>
    public const string DefaultUrl = "http://localhost:5120";

    /// <summary>
    /// Turns the configured value into the API's base address. Blank or missing means the default. Anything that
    /// isn't an absolute http(s) URL throws, naming the setting: failing at start-up beats every tool call failing
    /// later with a connection error that points nowhere.
    /// </summary>
    public static Uri Resolve(string? configured) => Validate(string.IsNullOrWhiteSpace(configured) ? DefaultUrl : configured.Trim(), SettingName);

    /// <summary>The notes API's address, or null when MCPFM_NOTES_API_URL is blank or missing. A bad value throws, naming the setting.</summary>
    public static Uri? ResolveNotes(string? configured) =>
        string.IsNullOrWhiteSpace(configured) ? null : Validate(configured.Trim(), NotesSettingName);

    private static Uri Validate(string value, string settingName)
    {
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
                $"{settingName} must be an http or https URL with only scheme://host:port, no path, such as {DefaultUrl}, but it is '{value}'.");
        }

        return uri;
    }
}
