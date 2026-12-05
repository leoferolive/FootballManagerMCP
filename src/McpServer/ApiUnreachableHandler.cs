using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace McpServer;

/// <summary>
/// Turns "the API isn't running" into an answer the model can act on: a 503 saying what to start, rather than a
/// connection error that fails the tool call without a word on why. A request that outlives its timeout
/// (reads and writes have separate ones) becomes a 504 saying so, and warning that a write may have been applied in part.
/// </summary>
public sealed class ApiUnreachableHandler : DelegatingHandler
{
    /// <summary>
    /// How long a read (GET) may take. The handler enforces it, not <see cref="HttpClient.Timeout"/> (left infinite),
    /// so that its expiry can be told apart from the client cancelling the tool call.
    /// </summary>
    public static readonly TimeSpan ReadTimeout = TimeSpan.FromMinutes(3);

    /// <summary>
    /// How long a write may take. A whole tactic written to the game, one step after another, takes up to a minute
    /// or two; writes get their own limit so that tuning one never shortens the other.
    /// </summary>
    public static readonly TimeSpan WriteTimeout = TimeSpan.FromMinutes(3);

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

        try
        {
            return await base.SendAsync(request, linked.Token);
        }
        catch (HttpRequestException exception)
        {
            // A write can fail half way (the connection drops after some steps), so say so before a retry.
            var writeWarning = isRead
                ? ""
                : " If this was a write, the game may have applied part of it: read the current state before repeating it.";

            return Problem(request, HttpStatusCode.ServiceUnavailable,
                $"The Football Manager API isn't answering on {request.RequestUri?.GetLeftPart(UriPartial.Authority)}.",
                "Start it (docker compose up -d in the repository, or dotnet run --project " +
                "src/FootballManager/FootballManager.Api), or check MCPFM_API_URL, then try again. " + exception.Message + writeWarning);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            return Problem(request, HttpStatusCode.GatewayTimeout,
                $"The Football Manager API didn't answer within {Describe(limit)}.",
                "If this was a write (set_tactic, set_training, ...), the game may have applied part of it: read the " +
                "current state (get_tactics, get_training, ...) before repeating it.");
        }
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
