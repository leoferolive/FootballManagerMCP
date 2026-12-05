using System.Text.RegularExpressions;

namespace FootballManager.Api.Extensions;

/// <summary>
/// Lets one API request reach the game at a time. Reading another team briefly makes it the game's current team (its
/// players, fixtures and tactic answer for it until the user's own is put back), so a request running alongside could
/// read that team's data, or write its tactic. Requests wait their turn instead; the health check doesn't.
/// </summary>
public sealed class OneGameRequestAtATime(RequestDelegate next)
{
    private const string ApiPrefix = "/api";

    /// <summary>
    /// The HttpContext item set when the status request found the game busy with another request: it answers at once
    /// instead of queueing (a request stuck on the game would hold it for the game's whole timeout).
    /// </summary>
    public const string GameBusyKey = "MCPFM.GameBusy";

    // api/v1/status, whatever the version.
    private static readonly Regex StatusPath = new(@"^/api/v[^/]+/status/?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // One per middleware instance, i.e. per API pipeline: the process runs one, so it is one gate for the game, and test
    // hosts running side by side each get their own instead of contending for a process-wide lock.
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task InvokeAsync(HttpContext context)
    {
        if (!context.Request.Path.StartsWithSegments(ApiPrefix))
        {
            await next(context);
            return;
        }

        var busy = false;

        try
        {
            // The status doesn't take its turn: busy means it answers without reading the game.
            if (IsStatus(context.Request.Path))
            {
                busy = !await _gate.WaitAsync(0, context.RequestAborted);
            }
            else
            {
                await _gate.WaitAsync(context.RequestAborted);
            }
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // The client gave up while waiting its turn: nothing ran, and there's no one to answer.
            return;
        }

        if (busy)
        {
            context.Items[GameBusyKey] = true;
            await next(context);
            return;
        }

        try
        {
            await next(context);
        }
        finally
        {
            _gate.Release();
        }
    }

    private static bool IsStatus(PathString path)
    {
        return StatusPath.IsMatch(path.Value ?? string.Empty);
    }
}
