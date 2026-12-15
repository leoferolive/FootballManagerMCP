namespace McpServer;

public enum McpTransport
{
    Stdio,
    Http,
}

/// <summary>What the HTTP transport needs: the bearer token and where to listen.</summary>
public sealed record HttpSettings(string Token, string[] Urls);

/// <summary>
/// The settings of the remote (HTTP) mode. stdio stays the default and reads none of them. A bad value stops the server
/// at start-up with a message naming the setting.
/// </summary>
public static class TransportSettings
{
    public const string TransportSetting = "MCPFM_TRANSPORT";
    public const string ReadOnlySetting = "MCPFM_READONLY";
    public const string TokenSetting = "MCPFM_HTTP_TOKEN";
    public const string UrlsSetting = "MCPFM_HTTP_URLS";

    public const string DefaultUrl = "http://127.0.0.1:5130";

    /// <summary>The shortest token accepted: 32 characters (for example 24 random bytes in base64).</summary>
    public const int MinTokenLength = 32;

    public static McpTransport ResolveTransport(string? configured)
    {
        if (string.IsNullOrWhiteSpace(configured))
        {
            return McpTransport.Stdio;
        }

        return configured.Trim().ToLowerInvariant() switch
        {
            "stdio" => McpTransport.Stdio,
            "http" => McpTransport.Http,
            _ => throw new InvalidOperationException($"{TransportSetting} must be 'stdio' or 'http', but it is '{configured}'."),
        };
    }

    /// <summary>Blank means <paramref name="defaultValue"/>.</summary>
    public static bool ResolveReadOnly(string? configured, bool defaultValue)
    {
        if (string.IsNullOrWhiteSpace(configured))
        {
            return defaultValue;
        }

        return configured.Trim().ToLowerInvariant() switch
        {
            "true" or "1" or "yes" or "on" => true,
            "false" or "0" or "no" or "off" => false,
            _ => throw new InvalidOperationException($"{ReadOnlySetting} must be true or false, but it is '{configured}'."),
        };
    }

    public static HttpSettings ResolveHttp(string? token, string? urls)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new InvalidOperationException(
                $"{TokenSetting} is required with {TransportSetting}=http: the server won't start without a bearer token.");
        }

        token = token.Trim();
        if (token.Length < MinTokenLength)
        {
            throw new InvalidOperationException($"{TokenSetting} must have at least {MinTokenLength} characters.");
        }

        var list = (string.IsNullOrWhiteSpace(urls) ? DefaultUrl : urls)
            .Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var url in list)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
            {
                throw new InvalidOperationException($"{UrlsSetting} must list http or https URLs separated by ';', but it has '{url}'.");
            }
        }

        if (list.Length == 0)
        {
            throw new InvalidOperationException($"{UrlsSetting} lists no URL.");
        }

        return new HttpSettings(token, list);
    }
}
