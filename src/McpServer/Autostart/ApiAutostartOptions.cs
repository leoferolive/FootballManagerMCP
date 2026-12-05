namespace McpServer.Autostart;

/// <summary>The MCP server's auto-start settings, read from environment variables (or configuration).</summary>
/// <param name="Enabled">MCPFM_API_AUTOSTART. Off by default: starting a process that outlives the client is opt-in.</param>
/// <param name="ApiPath">MCPFM_API_PATH, or null to look for the API next to the MCP server (see <see cref="ApiCommandResolver"/>).</param>
public sealed record ApiAutostartOptions(bool Enabled, string? ApiPath)
{
    public const string AutostartSetting = "MCPFM_API_AUTOSTART";
    public const string PathSetting = "MCPFM_API_PATH";

    public static ApiAutostartOptions Resolve(string? autostart, string? apiPath)
    {
        var path = string.IsNullOrWhiteSpace(apiPath) ? null : apiPath.Trim().Trim('"');
        return new ApiAutostartOptions(ParseSwitch(autostart), path);
    }

    private static bool ParseSwitch(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        // A typo must not silently turn the feature on or off: stop at start-up, like MCPFM_API_URL does.
        return value.Trim().ToLowerInvariant() switch
        {
            "true" or "1" or "yes" or "on" => true,
            "false" or "0" or "no" or "off" => false,
            _ => throw new InvalidOperationException(
                $"{AutostartSetting} must be true or false, but it is '{value.Trim()}'.")
        };
    }
}
