namespace McpServer.Autostart;

/// <summary>GET /health with a short timeout (the endpoint is outside the API's one-request-at-a-time lock).</summary>
public sealed class HttpApiHealthProbe(Uri apiUrl) : IApiHealthProbe, IDisposable
{
    /// <summary>The header the API sets on every answer with its version.</summary>
    public const string VersionHeader = "X-MCPFM-Version";

    private readonly HttpClient _http = new() { BaseAddress = apiUrl, Timeout = TimeSpan.FromSeconds(1) };

    public async Task<ApiHealth> CheckAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var response = await _http.GetAsync("/health", cancellationToken);
            var version = response.Headers.TryGetValues(VersionHeader, out var values) ? values.FirstOrDefault() : null;
            return new ApiHealth(response.IsSuccessStatusCode, version);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return new ApiHealth(false, null);
        }
    }

    public void Dispose() => _http.Dispose();
}
