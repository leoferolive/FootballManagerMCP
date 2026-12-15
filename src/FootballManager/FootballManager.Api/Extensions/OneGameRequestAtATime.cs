using System.Text.RegularExpressions;

namespace FootballManager.Api.Extensions;

/// <summary>
/// Lets one API request reach the game at a time. Reading another team briefly makes it the game's current team (its
/// players, fixtures and tactic answer for it until the user's own is put back), so a request running alongside could
/// read that team's data, or write its tactic. Requests wait their turn instead; the health check doesn't.
/// </summary>
public sealed class OneGameRequestAtATime(RequestDelegate next, GameGate gate)
{
    private const string ApiPrefix = "/api";

    /// <summary>
    /// The HttpContext item set when the status request found the game busy with another request: it answers at once
    /// instead of queueing (a request stuck on the game would hold it for the game's whole timeout).
    /// </summary>
    public const string GameBusyKey = "MCPFM.GameBusy";

    // api/v1/status, whatever the version.
    private static readonly Regex StatusPath = new(@"^/api/v[^/]+/status/?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // api/v1/career-notes: files, not the game; they neither wait for nor hold the game's turn.
    private static readonly Regex NotesPath = new(@"^/api/v[^/]+/career-notes(/|$)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public async Task InvokeAsync(HttpContext context)
    {
        if (!context.Request.Path.StartsWithSegments(ApiPrefix) || NotesPath.IsMatch(context.Request.Path.Value ?? string.Empty))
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
                busy = !await gate.TryEnterAsync(context.RequestAborted);
            }
            else
            {
                await gate.WaitAsync(context.RequestAborted);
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
            gate.Release();
        }
    }

    private static bool IsStatus(PathString path)
    {
        return StatusPath.IsMatch(path.Value ?? string.Empty);
    }
}
