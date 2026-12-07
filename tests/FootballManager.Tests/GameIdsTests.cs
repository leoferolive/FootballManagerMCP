using System.Net;
using System.Text;
using FootballManager.Application.Exceptions;
using FootballManager.Domain.Scouting;
using FootballManager.Domain.Status;
using FootballManager.Infrastructure.Clients;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Mappings;
using Microsoft.Extensions.Logging;
using Mapster;
using NSubstitute;

namespace FootballManager.Tests;

// The ids MCPFM sends are looked up by name in the plugin's /enums and /ids: the game's number wins and a difference is
// warned about; a name the game lacks, or a plugin that can't answer, leaves the number the code holds, unverified.
public class GameIdsTests
{
    private const string ActionEnum =
        "\"FM.GamePlugin.ActionID\":{\"PersonAssignScoutToPlayersClub\":1363818831,\"PersonAddPlayersToShortlist\":1097488485," +
        "\"PersonRemovePlayersFromShortlist\":1500280650,\"PersonOfferTrialToPlayer\":1749513580," +
        "\"PersonWithdrawPlayerTransferOffer\":1951493231,\"PersonTerminateTrial\":1299399024,\"PersonSetPlayersTransferStatus\":1766943801}";

    // Every event the code sends by name, as the game has them today, with EventFmxDoAction as the one with a number.
    private static readonly string EventEnum =
        "\"FM.GamePlugin.InteropEventIDs\":{\"EventFmxDoAction\":44," +
        string.Join(',', GameIdSpecs.All.Where(spec => spec.Kind == IdKind.EventName).Select((spec, index) => $"\"{spec.Name}\":{100 + index}")) + "}";

    private const string FieldValues =
        "\"Date\":1131498817,\"IndividualTrainingType\":1916366156,\"IndividualTrainingTypeRow\":1916366157," +
        "\"PossibleIndividualTrainingTypes\":1147235651,\"SessionIndex\":1382758229," +
        // The position and out-of-possession names: the first and third as the game numbered them, the others stand-ins.
        "\"NewPositionAndRoleRow\":1484020313,\"IndividualTrainingPositionList\":1000000001," +
        "\"IndividualOOPTrainingRoleRow\":1177831020,\"PossibleIndividualOOPTrainingRoles\":1000000002";

    private const string Fields = "{\"ids\":{" + FieldValues + "},\"ambiguous\":[]}";

    private const string StatusText = "bridge: MCPFM Bridge 0.13.1\nproduct: Football Manager 27 27.1.1.2511875\nunity: 6000.3.18f1-custom\nfocused: False\n";

    private readonly ListLogger _logger = new();
    private readonly List<string> _paths = [];

    private readonly FakeTime _time = new();

    private GameIds Ids(Func<string, (HttpStatusCode, string)> answer, ResolvedIdsCache? cache = null)
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(new Plugin(path =>
        {
            _paths.Add(path);
            return answer(path);
        }))
        { BaseAddress = new Uri("http://localhost:5121") });

        var bridge = new GameBridge(factory, Microsoft.Extensions.Logging.Abstractions.NullLogger<GameBridge>.Instance, new OwnTeamState());

        return new GameIds(bridge, cache ?? new ResolvedIdsCache(), _logger, _time);
    }

    private static (HttpStatusCode, string) Ok(string body) => (HttpStatusCode.OK, body);

    private static (HttpStatusCode, string) Today(string path)
    {
        return path.StartsWith("/status", StringComparison.Ordinal) ? Ok(StatusText)
            : path.StartsWith("/enums", StringComparison.Ordinal) ? Ok("{" + ActionEnum + "," + EventEnum + "}")
            : path.StartsWith("/ids", StringComparison.Ordinal) ? Ok(Fields)
            : (HttpStatusCode.NotFound, "Unknown endpoint.");
    }

    private static (HttpStatusCode, string) NoIdsEndpoint(string path)
    {
        return path.StartsWith("/ids", StringComparison.Ordinal) ? (HttpStatusCode.NotFound, "Unknown endpoint.") : Today(path);
    }

    private static IdCheck Find(IdReport report, string name) => report.Checks.Single(check => check.Name == name);

    [Fact]
    public async Task Names_that_resolve_to_the_numbers_the_code_holds_are_ok_and_not_warned_about()
    {
        var report = await Ids(Today).CheckAsync(refresh: false);

        Assert.Equal("ok", report!.Summary);
        Assert.Empty(_logger.Warnings);
        Assert.Equal(IdState.Ok, Find(report, "PersonTerminateTrial").State);
        Assert.Equal(1299399024, Find(report, "PersonTerminateTrial").Resolved);
        Assert.Equal(44, Find(report, "EventFmxDoAction").Resolved);
        Assert.Equal(IdState.Ok, Find(report, "Date").State);
        Assert.Equal(IdState.Ok, Find(report, "IndividualTrainingType").State);
    }

    [Fact]
    public async Task The_enums_and_the_fields_are_each_asked_once_and_kept_for_the_process()
    {
        var ids = Ids(Today);

        var first = await ids.GetAsync(default);
        var second = await ids.GetAsync(default);

        Assert.Same(first, second);
        Assert.Equal(3, _paths.Count);
        Assert.Equal("/status?format=json", _paths[0]);
        var enums = _paths.Single(path => path.StartsWith("/enums", StringComparison.Ordinal));
        Assert.Contains("FM.GamePlugin.ActionID", Uri.UnescapeDataString(enums));
        Assert.Contains("FM.GamePlugin.InteropEventIDs", Uri.UnescapeDataString(enums));
        var idsPath = _paths.Single(path => path.StartsWith("/ids?set=property&names=", StringComparison.Ordinal));
        Assert.Contains("IndividualTrainingType", idsPath);
    }

    [Fact]
    public async Task Refreshing_asks_the_game_again()
    {
        var ids = Ids(Today);
        await ids.GetAsync(default);

        await ids.CheckAsync(refresh: true);

        Assert.Equal(6, _paths.Count);
    }

    [Fact]
    public async Task The_resolved_numbers_are_the_ones_the_scouting_and_training_writes_use()
    {
        var resolved = await Ids(Today).GetAsync(default);

        Assert.Equal(1097488485u, resolved.ActionId(PlayerMenuAction.AddToShortlist));
        Assert.Equal(44, resolved.DoActionEvent);
        Assert.Equal("#1131498817", resolved.CardDateField);
        Assert.Equal("#1916366156", resolved.FocusTypeField);
    }

    [Fact]
    public async Task A_renumbered_id_uses_the_games_number_and_logs_a_warning()
    {
        var renumbered = ActionEnum.Replace("1299399024", "1299399999");
        var moved = EventEnum.Replace("\"EventFmxDoAction\":44", "\"EventFmxDoAction\":45");
        var fields = Fields.Replace("1131498817", "1131498818");
        var ids = Ids(path => path.StartsWith("/status", StringComparison.Ordinal) ? Ok(StatusText) : path.StartsWith("/enums", StringComparison.Ordinal) ? Ok("{" + renumbered + "," + moved + "}") : Ok(fields));

        var resolved = await ids.GetAsync(default);
        var report = (await ids.CheckAsync(refresh: false))!;

        Assert.Equal(1299399999u, resolved.ActionId(PlayerMenuAction.EndTrial));
        Assert.Equal(45, resolved.DoActionEvent);
        Assert.Equal("#1131498818", resolved.CardDateField);
        Assert.Equal("divergent", report.Summary);
        Assert.Equal(IdState.Different, Find(report, "PersonTerminateTrial").State);
        Assert.Equal(1299399024, Find(report, "PersonTerminateTrial").Expected);
        Assert.Equal(3, _logger.Warnings.Count);
        Assert.Contains(_logger.Warnings, warning => warning.Contains("PersonTerminateTrial") && warning.Contains("1299399999") && warning.Contains("1299399024"));
    }

    [Fact]
    public async Task A_name_the_game_lacks_keeps_the_number_the_code_holds_and_is_reported_not_found()
    {
        var gone = ActionEnum.Replace("\"PersonOfferTrialToPlayer\":1749513580,", "");
        var ids = Ids(path => path.StartsWith("/status", StringComparison.Ordinal) ? Ok(StatusText) : path.StartsWith("/enums", StringComparison.Ordinal) ? Ok("{" + gone + "," + EventEnum + "}") : Ok(Fields));

        var resolved = await ids.GetAsync(default);
        var report = (await ids.CheckAsync(refresh: false))!;

        Assert.Equal(1749513580u, resolved.ActionId(PlayerMenuAction.OfferTrial));
        Assert.Equal(IdState.NotFound, Find(report, "PersonOfferTrialToPlayer").State);
        Assert.Null(Find(report, "PersonOfferTrialToPlayer").Resolved);
        Assert.Equal("unverified", report.Summary);
        Assert.Single(_logger.Warnings, warning => warning.Contains("PersonOfferTrialToPlayer"));
    }

    [Fact]
    public async Task A_field_name_the_set_lacks_or_shares_between_ids_comes_back_null_and_is_not_found()
    {
        var ids = Ids(path => path.StartsWith("/status", StringComparison.Ordinal) ? Ok(StatusText)
            : path.StartsWith("/enums", StringComparison.Ordinal)
                ? Ok("{" + ActionEnum + "," + EventEnum + "}")
                : Ok(Fields.Replace("\"Date\":1131498817", "\"Date\":null").Replace("\"ambiguous\":[]", "\"ambiguous\":[\"Date\"]")));

        var resolved = await ids.GetAsync(default);
        var report = (await ids.CheckAsync(refresh: false))!;

        Assert.Equal("#1131498817", resolved.CardDateField);
        Assert.Equal(IdState.NotFound, Find(report, "Date").State);
        Assert.Contains("Two ids", Find(report, "Date").Note);
    }

    [Fact]
    public async Task A_plugin_without_the_ids_endpoint_leaves_the_fields_unchecked_and_the_names_by_enum_still_resolved()
    {
        var ids = Ids(NoIdsEndpoint);

        var resolved = await ids.GetAsync(default);
        var report = (await ids.CheckAsync(refresh: false))!;

        Assert.Equal("#1131498817", resolved.CardDateField);
        Assert.Equal(IdState.NotChecked, Find(report, "Date").State);
        Assert.Contains("/ids", Find(report, "Date").Note);
        Assert.Equal(IdState.Ok, Find(report, "PersonAddPlayersToShortlist").State);
        Assert.Equal("unverified", report.Summary);
        Assert.Empty(_logger.Warnings);
    }

    [Fact]
    public async Task A_game_that_doesnt_answer_gives_no_report_falls_back_and_is_not_remembered()
    {
        var cache = new ResolvedIdsCache();
        var ids = Ids(_ => (HttpStatusCode.ServiceUnavailable, "down"), cache);

        var resolved = await ids.GetAsync(default);

        Assert.Null(await ids.CheckAsync(refresh: false));
        Assert.Equal(44, resolved.DoActionEvent);
        Assert.Equal(1363818831u, resolved.ActionId(PlayerMenuAction.AssignScout));
        Assert.Null(cache.Value);
    }

    [Fact]
    public async Task Ids_with_no_name_in_the_game_are_marked_unverifiable()
    {
        var report = (await Ids(Today).CheckAsync(refresh: false))!;

        var unverifiable = report.Checks.Where(check => check.State == IdState.Unverifiable).Select(check => check.Name).ToList();

        Assert.Contains("CompetitionConstants.StatIds", unverifiable);
        Assert.Contains("LineupMover.DragDropExtraData3", unverifiable);
        Assert.Contains("TrainingConstants.Holidays", unverifiable);
        Assert.Contains("TrainingConstants.MatchEvent", unverifiable);
        Assert.Contains("TrainingService.NoOutOfPossessionRole", unverifiable);
        Assert.Equal("ok", report.Summary);
    }

    [Fact]
    public void A_menu_entry_runs_when_it_sends_the_do_action_event_the_game_numbers_now()
    {
        var config = new TypeAdapterConfig();
        new MappingConfig().Register(config);
        var entry = new FootballManager.Infrastructure.Dtos.Scouting.BridgeMenuItemDto { Text = "Add", Event = 45 };
        var entries = new List<FootballManager.Infrastructure.Dtos.Scouting.BridgeMenuItemDto> { entry };

        var asDefault = entries.BuildAdapter(config).AdaptToType<List<MenuEntry>>();
        var asResolved = entries.BuildAdapter(config)
            .AddParameters(MappingConfig.DoActionEventParameter, 45)
            .AdaptToType<List<MenuEntry>>();
        var asWas = entries.BuildAdapter(config)
            .AddParameters(MappingConfig.DoActionEventParameter, ScoutingConstants.DoActionEventId)
            .AdaptToType<List<MenuEntry>>();

        Assert.False(asDefault.Single().CanRun);
        Assert.False(asWas.Single().CanRun);
        Assert.True(asResolved.Single().CanRun);
    }

    // ---- the status never waits long, and what is kept follows the game

    [Fact]
    public async Task A_game_that_hangs_leaves_the_ids_out_of_the_status_within_its_time()
    {
        var hung = new HangingHandler();
        var slow = new GameIds(Bridge(hung), new ResolvedIdsCache(), _logger, _time) { StatusTimeoutMs = 100 };

        var started = DateTime.UtcNow;
        var report = await slow.CheckAsync(refresh: false);

        Assert.Null(report);
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(3));
    }

    [Fact]
    public async Task A_caller_that_cancels_still_cancels()
    {
        var slow = new GameIds(Bridge(new HangingHandler()), new ResolvedIdsCache(), _logger, _time);
        using var cancel = new CancellationTokenSource(100);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => slow.CheckAsync(refresh: false, cancel.Token));
    }

    [Fact]
    public async Task The_enums_and_the_fields_are_asked_together_not_one_after_the_other()
    {
        var gate = new TaskCompletionSource();
        var inFlight = 0;
        var most = 0;
        var handler = new DelegateHandler(async path =>
        {
            if (path.StartsWith("/status", StringComparison.Ordinal))
            {
                return Ok(StatusText);
            }

            most = Math.Max(most, Interlocked.Increment(ref inFlight));

            if (most < 2)
            {
                await Task.WhenAny(gate.Task, Task.Delay(1000));
            }

            gate.TrySetResult();
            Interlocked.Decrement(ref inFlight);

            return Today(path);
        });

        await new GameIds(Bridge(handler), new ResolvedIdsCache(), _logger, _time).GetAsync(default);

        Assert.Equal(2, most);
    }

    [Fact]
    public async Task A_change_that_asks_for_the_ids_several_times_asks_the_game_once()
    {
        var ids = Ids(Today);

        await ids.GetAsync(default);
        await ids.GetAsync(default);
        await ids.GetForWriteAsync(WriteFeature.Training, default);
        await ids.CheckAsync(refresh: false);

        Assert.Equal(3, _paths.Count);
    }

    [Fact]
    public async Task What_was_resolved_is_used_by_the_next_request_while_the_versions_stand()
    {
        var cache = new ResolvedIdsCache();
        await Ids(Today, cache).GetAsync(default);
        _paths.Clear();

        await Ids(Today, cache).GetAsync(default);

        Assert.Equal(["/status?format=json"], _paths);
    }

    [Fact]
    public async Task Another_game_or_plugin_version_resolves_again()
    {
        var cache = new ResolvedIdsCache();
        await Ids(Today, cache).GetAsync(default);
        _paths.Clear();

        await Ids(path => path.StartsWith("/status", StringComparison.Ordinal)
            ? Ok(StatusText.Replace("2511875", "2599999")) : Today(path), cache).GetAsync(default);

        Assert.Equal(3, _paths.Count);
        Assert.Contains("2599999", cache.Value!.Version);

        _paths.Clear();
        await Ids(path => path.StartsWith("/status", StringComparison.Ordinal)
            ? Ok(StatusText.Replace("0.13.1", "0.14.0")) : Today(path), cache).GetAsync(default);

        Assert.Equal(3, _paths.Count);
        Assert.StartsWith("0.14.0|", cache.Value!.Version);
    }

    [Fact]
    public async Task A_game_that_closes_drops_what_was_resolved()
    {
        var cache = new ResolvedIdsCache();
        await Ids(Today, cache).GetAsync(default);
        Assert.NotNull(cache.Value);

        await Ids(_ => (HttpStatusCode.ServiceUnavailable, "down"), cache).GetAsync(default);

        Assert.Null(cache.Value);
    }

    [Fact]
    public async Task An_answer_missing_a_part_is_kept_only_for_a_while_then_asked_again()
    {
        var cache = new ResolvedIdsCache();
        await Ids(NoIdsEndpoint, cache).GetAsync(default);
        Assert.False(cache.Value!.Complete);
        _paths.Clear();

        _time.Advance(TimeSpan.FromMinutes(1));
        await Ids(NoIdsEndpoint, cache).GetAsync(default);
        Assert.Equal(["/status?format=json"], _paths);

        _time.Advance(GameIds.PartialRetry);
        _paths.Clear();
        await Ids(Today, cache).GetAsync(default);

        Assert.Equal(3, _paths.Count);
        Assert.True(cache.Value.Complete);
    }

    [Fact]
    public async Task Asking_for_the_report_again_refreshes_what_is_kept()
    {
        var cache = new ResolvedIdsCache();
        await Ids(Today, cache).GetAsync(default);
        _paths.Clear();

        await Ids(Today, cache).CheckAsync(refresh: true);

        Assert.Equal(3, _paths.Count);
    }

    // ---- changes the game can't be trusted for

    [Fact]
    public async Task A_change_is_refused_when_the_game_lacks_a_name_it_depends_on()
    {
        var gone = ActionEnum.Replace("\"PersonOfferTrialToPlayer\":1749513580,", "");
        var ids = Ids(path => path.StartsWith("/enums", StringComparison.Ordinal) ? Ok("{" + gone + "," + EventEnum + "}") : Today(path));

        var error = await Assert.ThrowsAsync<GameIncompatibleException>(() => ids.GetForWriteAsync(WriteFeature.PlayerMenu, default));

        Assert.Contains("PersonOfferTrialToPlayer", error.Message);
        Assert.Contains("/api/v1/compatibility", error.Message);
        await ids.GetForWriteAsync(WriteFeature.Training, default);
    }

    [Fact]
    public async Task A_renumbered_id_or_one_that_couldnt_be_checked_does_not_stop_a_change()
    {
        var renumbered = ActionEnum.Replace("1299399024", "1299399999");

        await Ids(path => path.StartsWith("/enums", StringComparison.Ordinal) ? Ok("{" + renumbered + "," + EventEnum + "}") : Today(path))
            .GetForWriteAsync(WriteFeature.PlayerMenu, default);
        await Ids(NoIdsEndpoint).GetForWriteAsync(WriteFeature.Training, default);
    }

    [Fact]
    public async Task The_position_and_out_of_possession_writes_need_the_game_to_know_their_events_and_fields()
    {
        var specs = GameIdSpecs.All.Where(spec => spec.Feature == WriteFeature.Training).Select(spec => spec.Name).ToList();

        Assert.Contains("EventFmxPlayerTrainingPositionChanged", specs);
        Assert.Contains("EventFmxPlayerOOPTrainingRoleChanged", specs);
        Assert.Contains("NewPositionAndRoleRow", specs);
        Assert.Contains("IndividualTrainingPositionList", specs);
        Assert.Contains("IndividualOOPTrainingRoleRow", specs);
        Assert.Contains("PossibleIndividualOOPTrainingRoles", specs);

        var gone = Ids(path => path.StartsWith("/ids", StringComparison.Ordinal)
            ? Ok(Fields.Replace("\"NewPositionAndRoleRow\":1484020313,", "").Replace("\"NewPositionAndRoleRow\":1484020313", ""))
            : Today(path));

        var error = await Assert.ThrowsAsync<GameIncompatibleException>(() => gone.GetForWriteAsync(WriteFeature.Training, default));

        Assert.Contains("NewPositionAndRoleRow", error.Message);
    }

    [Fact]
    public async Task A_field_two_ids_share_stops_the_training_changes()
    {
        var ids = Ids(path => path.StartsWith("/ids", StringComparison.Ordinal)
            ? Ok(Fields.Replace("\"Date\":1131498817", "\"Date\":null").Replace("\"ambiguous\":[]", "\"ambiguous\":[\"Date\"]"))
            : Today(path));

        var error = await Assert.ThrowsAsync<GameIncompatibleException>(() => ids.GetForWriteAsync(WriteFeature.Training, default));

        Assert.Contains("\"Date\"", error.Message);
        Assert.Contains("Two ids", error.Message);
    }

    [Fact]
    public async Task An_incompatible_change_is_answered_422_with_the_reason()
    {
        var context = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        context.Response.Body = new MemoryStream();

        var handled = await new FootballManager.Api.ExceptionHandler.GlobalExceptionHandler(
                Microsoft.Extensions.Logging.Abstractions.NullLogger<FootballManager.Api.ExceptionHandler.GlobalExceptionHandler>.Instance)
            .TryHandleAsync(context, new GameIncompatibleException("The game has no \"Date\"."), CancellationToken.None);

        Assert.True(handled);
        Assert.Equal(422, context.Response.StatusCode);
        context.Response.Body.Position = 0;
        using var body = await System.Text.Json.JsonDocument.ParseAsync(context.Response.Body);
        Assert.Contains("Date", body.RootElement.GetProperty("detail").GetString());
    }

    private GameBridge Bridge(HttpMessageHandler handler)
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(handler) { BaseAddress = new Uri("http://localhost:5121") });

        return new GameBridge(factory, Microsoft.Extensions.Logging.Abstractions.NullLogger<GameBridge>.Instance, new OwnTeamState());
    }

    private sealed class HangingHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return new HttpResponseMessage();
        }
    }

    private sealed class DelegateHandler(Func<string, Task<(HttpStatusCode, string)>> answer) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var (status, body) = await answer(request.RequestUri!.PathAndQuery);
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    private sealed class FakeTime : TimeProvider
    {
        private DateTimeOffset _now = new(2028, 7, 15, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }

    private sealed class ListLogger : ILogger<GameIds>
    {
        public List<string> Warnings { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Warning)
            {
                Warnings.Add(formatter(state, exception));
            }
        }
    }

    private sealed class Plugin(Func<string, (HttpStatusCode Status, string Body)> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var (status, body) = answer(request.RequestUri!.PathAndQuery);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }
}
