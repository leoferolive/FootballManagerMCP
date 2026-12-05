using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace McpServer;

/// <summary>
/// Turns "the API isn't running" into an answer the model can act on: a 503 saying what to start, rather than a
/// connection error that fails the tool call without a word on why. A request that outlives the client timeout
/// becomes a 504 saying so, and warning that a write may have been applied in part.
/// </summary>
public sealed class ApiUnreachableHandler : DelegatingHandler
{
    /// <summary>
    /// How long one API call may take. A whole tactic written to the game, one write after another, takes up to a
    /// minute or two.
    /// </summary>
    public static readonly TimeSpan RequestTimeout = TimeSpan.FromMinutes(3);

    // Plain text for the model to read: apostrophes as they are, not escaped as '.
    private static readonly JsonSerializerOptions Plain = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        try
        {
            return await base.SendAsync(request, cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            // A write can fail half way (the connection drops after some steps), so say so before a retry.
            var writeWarning = request.Method == HttpMethod.Get
                ? ""
                : " If this was a write, the game may have applied part of it: read the current state before repeating it.";

            return Problem(request, HttpStatusCode.ServiceUnavailable,
                $"The Football Manager API isn't answering on {request.RequestUri?.GetLeftPart(UriPartial.Authority)}.",
                "Start it (docker compose up -d in the repository, or dotnet run --project " +
                "src/FootballManager/FootballManager.Api), or check MCPFM_API_URL, then try again. " + exception.Message + writeWarning);
        }
        catch (OperationCanceledException)
        {
            // HttpClient's timeout cancels the token it hands down here, and no tool passes a token of its own,
            // so a cancellation at this point is the timeout.
            return Problem(request, HttpStatusCode.GatewayTimeout,
                $"The Football Manager API didn't answer within {RequestTimeout.TotalMinutes:0} minutes.",
                "If this was a write (set_tactic, set_training, ...), the game may have applied part of it: read the " +
                "current state (get_tactics, get_training, ...) before repeating it.");
        }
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
