using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Domain.Status;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos;
using FootballManager.Infrastructure.Dtos.Status;
using Mapster;
using Microsoft.Extensions.Logging;

namespace FootballManager.Infrastructure.Clients;

// Reads where the game stands from the plugin's /status, /session and a few /get paths. Every read is independent and
// short: a closed game, a plugin that doesn't answer or a game too busy to answer (a processing Continue keeps its
// main thread) leave that part out instead of failing the whole status. It uses the plugin's HTTP client directly
// because /status may be text (a plugin older than ?format=json), not JSON, and because the other clients' errors would make this one fail.
internal sealed class StatusBridgeClient(IHttpClientFactory httpClientFactory, ILogger<StatusBridgeClient> logger, GameBridge bridge) : IStatusGameClient
{
    private OwnTeamState ownTeamState => bridge.OwnTeamState;

    // The continue root isn't one of BridgeQuery's: the Continue button's own state.

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<GameReadings> ReadAsync(CancellationToken cancellationToken = default)
    {
        var readings = new GameReadings();
        HttpClient http;

        try
        {
            http = httpClientFactory.CreateClient(bridge.ClientName);
        }
        catch (GameUnavailableException exception)
        {
            // No target to read (none connected, or two with none asked for): the status says so itself, from the targets.
            logger.LogDebug(exception, "No game target to read the status from.");
            return readings;
        }

        var text = await TryReadAsync(
            http, StatusConstants.StatusEndpoint + StatusText.Query, (content, token) => content.ReadAsStringAsync(token)!, cancellationToken);

        if (text is null)
        {
            return readings;
        }

        (readings.Plugin, readings.Game) = StatusText.Parse(text);

        var session = await TryReadAsync(
            http, StatusConstants.SessionEndpoint, (content, token) => content.ReadFromJsonAsync<BridgeSessionDto>(JsonOptions, token), cancellationToken);

        if (session is null)
        {
            readings.Unanswered.Add("the save session");
            return readings;
        }

        readings.Save = session.Adapt<SaveStatus>();
        readings.SaveWarning = session.Warning;

        // Nothing in the career can be read until a save is fully loaded.
        if (readings.Save is { Loaded: true, Loading: false })
        {
            await ReadCareerAsync(http, readings, cancellationToken);
        }

        return readings;
    }

    private async Task ReadCareerAsync(HttpClient http, GameReadings readings, CancellationToken cancellationToken)
    {
        // A status asked after a failed restore is where the user's team is tried again (nothing else would, as the status reads
        // go straight to the plugin): when it still can't be put back the career isn't read (fails closed).
        if (ownTeamState.IsLost)
        {
            try
            {
                await OwnTeam.EnsureAsync(bridge, cancellationToken);
            }
            catch (GameUnavailableException exception)
            {
                logger.LogDebug(exception, "The user's team couldn't be put back for the status.");
            }
        }

        var date = TryGetAsync<BridgeGameDateDto>(http, BridgeQuery.FromGame().Props([StatusConstants.GameDate]).ToString(), cancellationToken);
        var flow = TryGetAsync<BridgeContinueDto>(http, StatusConstants.ContinueQuery, cancellationToken);
        var writeCheck = ReadWriteCheckAsync(http, cancellationToken);

        // The career is read from the human team: while the game may be on another team (a team read couldn't put the
        // user's back), it isn't read at all, so no team or live match is reported (fails closed).
        var career = ownTeamState.IsLost
            ? Task.FromResult<BridgeRecordDto<BridgeCareerDto>?>(null)
            : TryGetAsync<BridgeCareerDto>(
                http, BridgeQuery.FromHuman().Props([StatusConstants.TeamName, StatusConstants.TeamId, StatusConstants.OwnTeamId, StatusConstants.NextFixture, StatusConstants.NextFixtureDate, StatusConstants.LiveMatch]).ToString(),
                cancellationToken);

        await Task.WhenAll(date, flow, career, writeCheck);

        // A record without values is an answer the plugin shouldn't give: it counts as unanswered.
        var dateRecord = (await date)?.Values is null ? null : await date;
        var flowRecord = (await flow)?.Values is null ? null : await flow;
        var careerRecord = (await career)?.Values is null ? null : await career;

        if (dateRecord is null)
        {
            readings.Unanswered.Add("the game date");
        }
        else if (DateOnly.TryParse(dateRecord.Values.Date, CultureInfo.InvariantCulture, out var day))
        {
            readings.Date = day;
        }

        if (flowRecord is null)
        {
            readings.Unanswered.Add("the Continue state");
        }
        else
        {
            readings.ContinueState = flowRecord.Values.State;
        }

        var checkRead = await writeCheck;

        if (checkRead is { } verdict)
        {
            readings.WriteCheck = verdict.Status;
        }
        else
        {
            readings.Unanswered.Add("the write check");
        }

        if (careerRecord is null)
        {
            readings.Unanswered.Add("the team and live match");
        }
        else if (careerRecord.Values is { TeamId: { } current, OwnTeamId: { } own } && current != own)
        {
            // The game's current team isn't the user's (a team read left it, or a read the client gave up on was applied late):
            // nothing of it is reported as the user's, and the next request puts the user's back before it reaches the game.
            ownTeamState.IsLost = true;
            readings.TeamWarning = $"The game's current team is {careerRecord.Values.Team}, not the user's own: it is put back " +
                "before the next request. Ask again; nothing of the career is reported until then.";
        }
        else
        {
            if (careerRecord.Values is not { TeamId: not null, OwnTeamId: not null } && ownTeamState.FirstUnverifiable())
            {
                logger.LogWarning("The game didn't answer Team.UniqueId / Club.MainTeam.UniqueId: whether the user's team is the current one can't be verified.");
            }

            readings.Team = careerRecord.Values.Team;

            if (!(careerRecord.Pending ?? []).Contains(StatusConstants.NextFixtureDate)
                && !(careerRecord.Errors ?? []).ContainsKey(StatusConstants.NextFixtureDate)
                && DateOnly.TryParseExact(careerRecord.Values.NextFixtureDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var fixtureDay))
            {
                readings.NextMatchDate = fixtureDay;
            }

            readings.LiveMatch = LiveMatchOf(careerRecord);
        }

        // The plugin's own answer (the game's IsDuringMatch or the next fixture's flag, either true) wins when it gave
        // one: the fixture's flag alone stayed false during a live match (MatchLoading, FM 27.1.1).
        if (checkRead?.LiveMatch is { } pluginLive && (pluginLive || readings.LiveMatch is not true))
        {
            readings.LiveMatch = pluginLive;
        }

        // IsDuringMatch never answered: a false from the fixture flag alone isn't "no match", it's unknown (a true stays).
        if (checkRead is { DuringUnanswered: true } && readings.LiveMatch is not true)
        {
            readings.LiveMatch = null;
        }

        if (readings.LiveMatch is true)
        {
            await ReadMatchClockAsync(http, readings, cancellationToken);
        }
    }

    // The plugin's verdict on changes. A 404 is a plugin that predates /write-check: that's a verdict of its own (refused,
    // update the plugin). Any other failure (timeout, a game too busy to answer) is unknown, null, with no advice to
    // rebuild.
    private async Task<WriteCheckRead?> ReadWriteCheckAsync(HttpClient http, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(StatusConstants.ReadTimeoutMs);

        try
        {
            using var response = await http.GetAsync(
                $"{StatusConstants.WriteCheckEndpoint}?timeoutMs={StatusConstants.WriteCheckTimeoutMs}", timeout.Token);

            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                return new WriteCheckRead(new WriteStatus { Allowed = false, Reason = StatusConstants.PluginPredatesWriteCheck }, null);
            }

            if (!response.IsSuccessStatusCode)
            {
                logger.LogDebug("The plugin answered {Status} to {Path}", (int)response.StatusCode, StatusConstants.WriteCheckEndpoint);
                return null;
            }

            var check = await response.Content.ReadFromJsonAsync<BridgeWriteCheckDto>(JsonOptions, timeout.Token);
            return check is { Allowed: { } allowed }
                ? new WriteCheckRead(new WriteStatus { Allowed = allowed, Reason = allowed ? null : check.Reason }, check.LiveMatch, check.DuringMatchAnswered is false)
                : null;
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or OperationCanceledException
                                          && !cancellationToken.IsCancellationRequested)
        {
            logger.LogDebug(exception, "The plugin didn't answer {Path}", StatusConstants.WriteCheckEndpoint);
            return null;
        }
    }

    private sealed record WriteCheckRead(WriteStatus Status, bool? LiveMatch, bool DuringUnanswered = false);

    // The period and clock of the match being played, best effort: the Match root only exists during a match, so a
    // read that fails or is pending leaves them out without touching the rest of the status.
    private async Task ReadMatchClockAsync(HttpClient http, GameReadings readings, CancellationToken cancellationToken)
    {
        var match = await TryGetAsync<BridgeMatchDto>(http, StatusConstants.MatchQuery, cancellationToken);

        if (match?.Values is { } values)
        {
            readings.MatchPeriod = values.Period;
            readings.MatchTime = values.Time;
        }
    }

    // The game answers the next fixture's IsLiveMatch with true during its match and null otherwise (not false), so
    // answered-but-null means no match, as the plugin's WriteGuard reads it. A team without a next fixture never
    // answers it, but its fixture comes back as null or the game's null reference. Anything else (unanswered, or
    // rejected by the game) is unknown: the status fails closed.
    //
    // The plugin's /get gives up after a short quiet period and reports a path as pending, while the WriteGuard
    // waits up to its whole timeout. So the status can say "unknown" where a change would have gone through: the
    // difference is on the safe side.
    private static bool? LiveMatchOf(BridgeRecordDto<BridgeCareerDto> record)
    {
        var pending = record.Pending ?? [];
        var errors = record.Errors ?? [];

        if (errors.ContainsKey(StatusConstants.LiveMatch))
        {
            return null;
        }

        if (!pending.Contains(StatusConstants.LiveMatch))
        {
            return record.Values.LiveMatch is true;
        }

        var fixtureAnswered = !pending.Contains(StatusConstants.NextFixture) && !errors.ContainsKey(StatusConstants.NextFixture);
        return fixtureAnswered && NoFixture(record.Values.NextFixture) ? false : null;
    }

    internal static bool NoFixture(JsonElement? fixture)
    {
        return fixture is null
               || fixture.Value.ValueKind == JsonValueKind.Null
               || fixture.Value.ValueKind == JsonValueKind.Object
               && fixture.Value.EnumerateObject().Count() == 1
               && fixture.Value.TryGetProperty("$type", out var type)
               && type.GetString() == StatusConstants.NullReferenceType;
    }

    private Task<BridgeRecordDto<T>?> TryGetAsync<T>(HttpClient http, string query, CancellationToken cancellationToken)
        where T : new()
    {
        return TryReadAsync(
            http,
            $"{query}&timeoutMs={StatusConstants.GameAnswerTimeoutMs}",
            (content, token) => content.ReadFromJsonAsync<BridgeRecordDto<T>>(JsonOptions, token),
            cancellationToken);
    }

    // Null when the plugin couldn't answer: not running, refused, too slow, or an answer that isn't what it should be.
    private async Task<T?> TryReadAsync<T>(HttpClient http, string path, Func<HttpContent, CancellationToken, Task<T?>> read, CancellationToken cancellationToken)
        where T : class
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(StatusConstants.ReadTimeoutMs);

        try
        {
            using var response = await http.GetAsync(path, timeout.Token);

            if (!response.IsSuccessStatusCode)
            {
                logger.LogDebug("The plugin answered {Status} to {Path}", (int)response.StatusCode, path.Split('?')[0]);
                return null;
            }

            return await read(response.Content, timeout.Token);
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or OperationCanceledException
                                          && !cancellationToken.IsCancellationRequested)
        {
            logger.LogDebug(exception, "The plugin didn't answer {Path}", path.Split('?')[0]);
            return null;
        }
    }
}
