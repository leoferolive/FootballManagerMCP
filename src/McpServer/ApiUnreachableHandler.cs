using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using McpServer.Autostart;

namespace McpServer;

/// <summary>
/// Turns "the API isn't running" into an answer the model can act on: a 503 saying what to start, rather than a
/// connection error that fails the tool call without a word on why. An answer cut off mid-body is a 502 that says so
/// (the API is running). A request that outlives its timeout
/// (reads and writes have separate ones) becomes a 504 saying so, and warning that a write may have been applied in part.
/// </summary>
public sealed class ApiUnreachableHandler(IApiLauncher? launcher = null) : DelegatingHandler
{
    /// <summary>
    /// How long a read (GET) may take. The handler enforces it, not <see cref="HttpClient.Timeout"/> (left infinite),
    /// so that its expiry can be told apart from the client cancelling the tool call.
    /// </summary>
    public static readonly TimeSpan ReadTimeout = TimeSpan.FromMinutes(3);

    /// <summary>
    /// How long a write may take, counting the wait for the API's one-request lock. A tactic written step by step takes
    /// a minute or two, and trials or scouting for up to 50 players take longer; a write that outlives it is stopped
    /// between steps by the API (the cancellation ends it safely), so the limit can be generous. Separate from the
    /// read limit so that tuning one never shortens the other.
    /// </summary>
    public static readonly TimeSpan WriteTimeout = TimeSpan.FromMinutes(10);

    // Plain text for the model to read: apostrophes as they are, not escaped as '.
    private static readonly JsonSerializerOptions Plain = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Overrides <see cref="ReadTimeout"/> for this handler (tests).</summary>
    public TimeSpan? ReadTimeoutOverride { get; init; }

    /// <summary>Overrides <see cref="WriteTimeout"/> for this handler (tests).</summary>
    public TimeSpan? WriteTimeoutOverride { get; init; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        // Cancelled before it began: nothing is sent.
        cancellationToken.ThrowIfCancellationRequested();

        var isRead = request.Method == HttpMethod.Get;
        var limit = isRead ? ReadTimeoutOverride ?? ReadTimeout : WriteTimeoutOverride ?? WriteTimeout;

        // The caller's token (a cancelled tool call) passes through untouched: a cancellation is never turned into a
        // timeout answer. Only this handler's own expiry is.
        using var timeout = new CancellationTokenSource(limit);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);

        // Kept outside the try so that a body that fails to arrive can still be disposed, whatever ends the call.
        HttpResponseMessage? response = null;
        ApiLaunchResult? launch = null;

        try
        {
            try
            {
                response = await base.SendAsync(request, linked.Token);
            }
            catch (HttpRequestException exception) when (launcher is { Enabled: true } && exception.HttpRequestError == HttpRequestError.ConnectionError)
            {
                // ConnectionError means the TCP connection was never made (refused), so no byte of the request, a write
                // included, reached anything: it is safe to start the API and send it once more. (Checked against a real
                // socket: a reset after the request was sent is HttpRequestError.Unknown or ResponseEnded, not this.)
                // The wait counts against the timeout below, and a cancelled tool call stops it.
                try
                {
                    launch = await launcher.EnsureRunningAsync(linked.Token);
                }
                catch (OperationCanceledException) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
                {
                    // The call's own time limit ran out while the API was starting: say that, not "the write may have been applied".
                    launch = new ApiLaunchResult(ApiLaunchOutcome.Failed,
                        $"Starting it took longer than this call's limit of {Describe(limit)}.");
                }

                if (!launch.Running)
                {
                    throw;
                }

                response = await base.SendAsync(request, linked.Token);
            }

            // The body counts too: HttpClient would buffer it after this returns, outside the timeout.
            await response.Content.LoadIntoBufferAsync(linked.Token);
            return response;
        }
        catch (HttpRequestException exception) when (response is not null)
        {
            // The API answered, then the connection dropped while its body was being read: it is running, so don't say
            // otherwise. A write got through to it and may have been applied, in whole or in part.
            response.Dispose();

            var writeWarning = isRead
                ? ""
                : " This was a write and the API received it, so the game may have applied it, in whole or in part: " +
                  "read the current state (get_tactics, get_training, ...) before repeating it.";

            return Problem(request, HttpStatusCode.BadGateway,
                $"The Football Manager API's answer from {request.RequestUri?.GetLeftPart(UriPartial.Authority)} was cut off.",
                "The connection dropped while the response was being read. " + exception.Message + writeWarning);
        }
        catch (HttpRequestException exception)
        {
            // A write can fail half way (the connection drops after some steps), so say so before a retry.
            var writeWarning = isRead
                ? ""
                : " If this was a write, the game may have applied part of it: read the current state before repeating it.";

            return Problem(request, HttpStatusCode.ServiceUnavailable,
                $"The Football Manager API isn't answering on {request.RequestUri?.GetLeftPart(UriPartial.Authority)}.",
                StartAdvice(launcher, launch) + exception.Message + writeWarning);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            response?.Dispose();

            return Problem(request, HttpStatusCode.GatewayTimeout,
                $"The Football Manager API didn't answer within {Describe(limit)}.",
                "If this was a write (set_tactic, set_training, ...), the game may have applied part of it: read the " +
                "current state (get_tactics, get_training, ...) before repeating it.");
        }
        catch
        {
            // The client's cancellation (or anything else) propagates, without leaking a half-read response.
            response?.Dispose();
            throw;
        }
    }

    private static string StartAdvice(IApiLauncher? launcher, ApiLaunchResult? launch)
    {
        if (launcher is not { Enabled: true })
        {
            return "Start it (docker compose up -d in the repository, or dotnet run --project " +
                   "src/FootballManager/FootballManager.Api), or check MCPFM_API_URL, then try again. " +
                   "To have the MCP server start it by itself, set MCPFM_API_AUTOSTART=true in this server's environment (see the README). ";
        }

        var why = launch is { Running: false } ? launch.Reason : "It was started, but still refused the connection.";
        return $"The MCP server tried to start it (MCPFM_API_AUTOSTART is on) and couldn't: {why} " +
               "Start it by hand (Iniciar-API.cmd, or dotnet run --project src/FootballManager/FootballManager.Api), " +
               "or check MCPFM_API_URL and MCPFM_API_PATH, then try again. ";
    }

    private static string Describe(TimeSpan limit)
    {
        return limit >= TimeSpan.FromMinutes(1)
            ? string.Create(CultureInfo.InvariantCulture, $"{limit.TotalMinutes:0.##} minutes")
            : string.Create(CultureInfo.InvariantCulture, $"{limit.TotalSeconds:0.##} seconds");
    }

    private static HttpResponseMessage Problem(HttpRequestMessage request, HttpStatusCode statusCode, string title, string detail)
    {
        var problem = JsonSerializer.Serialize(new { title, detail }, Plain);

        return new HttpResponseMessage(statusCode)
        {
            RequestMessage = request,
            Content = new StringContent(problem, Encoding.UTF8, "application/json")
        };
    }
}
