using System.Net;
using System.Text;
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
        "\"PersonWithdrawPlayerTransferOffer\":1951493231,\"PersonTerminateTrial\":1299399024}";

    // Every event the code sends by name, as the game has them today, with EventFmxDoAction as the one with a number.
    private static readonly string EventEnum =
        "\"FM.GamePlugin.InteropEventIDs\":{\"EventFmxDoAction\":44," +
        string.Join(',', GameIdSpecs.All.Where(spec => spec.Kind == IdKind.EventName).Select((spec, index) => $"\"{spec.Name}\":{100 + index}")) + "}";

    private const string Fields =
        "{\"Date\":1131498817,\"IndividualTrainingType\":1916366156,\"IndividualTrainingTypeRow\":1916366157," +
        "\"PossibleIndividualTrainingTypes\":1147235651,\"SessionIndex\":1382758229}";

    private readonly ListLogger _logger = new();
    private readonly List<string> _paths = [];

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

        return new GameIds(bridge, cache ?? new ResolvedIdsCache(), _logger);
    }

    private static (HttpStatusCode, string) Ok(string body) => (HttpStatusCode.OK, body);

    private static (HttpStatusCode, string) Today(string path)
    {
        return path.StartsWith("/enums", StringComparison.Ordinal) ? Ok("{" + ActionEnum + "," + EventEnum + "}")
            : path.StartsWith("/ids", StringComparison.Ordinal) ? Ok(Fields)
            : (HttpStatusCode.NotFound, "Unknown endpoint.");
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
        Assert.Equal(2, _paths.Count);
        Assert.Contains("FM.GamePlugin.ActionID", Uri.UnescapeDataString(_paths[0]));
        Assert.Contains("FM.GamePlugin.InteropEventIDs", Uri.UnescapeDataString(_paths[0]));
        Assert.StartsWith("/ids?set=property&names=", _paths[1]);
        Assert.Contains("IndividualTrainingType", _paths[1]);
    }

    [Fact]
    public async Task Refreshing_asks_the_game_again()
    {
        var ids = Ids(Today);
        await ids.GetAsync(default);

        await ids.CheckAsync(refresh: true);

        Assert.Equal(4, _paths.Count);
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
        var ids = Ids(path => path.StartsWith("/enums", StringComparison.Ordinal) ? Ok("{" + renumbered + "," + moved + "}") : Ok(fields));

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
        var ids = Ids(path => path.StartsWith("/enums", StringComparison.Ordinal) ? Ok("{" + gone + "," + EventEnum + "}") : Ok(Fields));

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
        var ids = Ids(path => path.StartsWith("/enums", StringComparison.Ordinal)
            ? Ok("{" + ActionEnum + "," + EventEnum + "}")
            : Ok(Fields.Replace("\"Date\":1131498817", "\"Date\":null")));

        var resolved = await ids.GetAsync(default);
        var report = (await ids.CheckAsync(refresh: false))!;

        Assert.Equal("#1131498817", resolved.CardDateField);
        Assert.Equal(IdState.NotFound, Find(report, "Date").State);
    }

    [Fact]
    public async Task A_plugin_without_the_ids_endpoint_leaves_the_fields_unchecked_and_the_names_by_enum_still_resolved()
    {
        var ids = Ids(path => path.StartsWith("/enums", StringComparison.Ordinal)
            ? Ok("{" + ActionEnum + "," + EventEnum + "}")
            : (HttpStatusCode.NotFound, "Unknown endpoint."));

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
