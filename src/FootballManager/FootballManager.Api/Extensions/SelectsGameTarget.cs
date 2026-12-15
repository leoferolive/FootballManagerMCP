using System.Text.RegularExpressions;
using FootballManager.Application.Targets;

namespace FootballManager.Api.Extensions;

/// <summary>
/// With several game targets (the PC's, the Steam Deck's), routes each request to the one game connected, because only one may be
/// at a time. A read may name its target (header X-MCPFM-Target or ?target=), the only way to read while two are connected;
/// anything that isn't a read goes only to the one connected game. A request that can't be routed fails when it reaches the
/// game, with the reason (none connected, two connected): the status and the targets list answer all the same. With the
/// single bridge it does nothing. It runs after OneGameRequestAtATime: the target is chosen when the request's turn comes,
/// not before it waits, so a game opened meanwhile is seen.
/// </summary>
public sealed class SelectsGameTarget(RequestDelegate next)
{
    public const string HeaderName = "X-MCPFM-Target";
    public const string QueryName = "target";

    // api/v1/status, api/v1/targets and the career notes (files, not the game) need no target.
    private static readonly Regex NoTargetPath = new(@"^/api/v[^/]+/(targets|career-notes)(/|$)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex StatusPath = new(@"^/api/v[^/]+/status/?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public async Task InvokeAsync(HttpContext context, IGameTargets targets, RequestTarget request)
    {
        var path = context.Request.Path.Value ?? string.Empty;

        // The gate found the game busy: the status answers at once without reading any game, so no target is probed for it.
        if (context.Items.ContainsKey(OneGameRequestAtATime.GameBusyKey) || !targets.IsMultiTarget || !context.Request.Path.StartsWithSegments("/api") || NoTargetPath.IsMatch(path))
        {
            await next(context);
            return;
        }

        var requested = context.Request.Headers[HeaderName].FirstOrDefault() ?? context.Request.Query[QueryName].FirstOrDefault();
        requested = string.IsNullOrWhiteSpace(requested) ? null : requested.Trim();

        var isRead = HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method);

        // A change never takes a target of its own: it goes to the one game connected, or is refused.
        var selection = await targets.SelectAsync(requested, write: !isRead, context.RequestAborted);

        if (requested is not null && targets.Names.All(name => !string.Equals(name, requested, StringComparison.OrdinalIgnoreCase)))
        {
            await Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Alvo desconhecido.", detail: selection.Problem).ExecuteAsync(context);
            return;
        }

        request.Name = selection.Name;
        request.Problem = selection.Problem;

        // The status always answers: with no target chosen it reads the first one that answers, so the game's state is still seen.
        if (selection.Name is null && StatusPath.IsMatch(path) && !(await targets.GetAsync(context.RequestAborted)).Conflict)
        {
            var overview = await targets.GetAsync(context.RequestAborted);
            request.Name = (overview.Targets.FirstOrDefault(target => target.Reachable) ?? overview.Targets[0]).Name;
            request.Problem = null;
        }

        if (request.Name is null)
        {
            await next(context);
            return;
        }

        using (targets.BeginRequest(request.Name))
        {
            await next(context);
        }
    }
}
