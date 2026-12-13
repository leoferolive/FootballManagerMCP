using System.Net;
using System.Text;
using FootballManager.Infrastructure.Clients;
using Mapster;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FootballManager.Tests;

public class StatusBridgeClientTests
{
    private const string StatusBody =
        "bridge: MCPFM Bridge 0.13.1\nproduct: Football Manager 27 27.1.1.2511875\nunity: 6000.3.18f1-custom\n" +
        "scene: b592\nfocused: False, runInBackground: True\nframe: 12\nuiDocuments: 7\n";

    // What /status?format=json answers (an indented body, with the real plugin's CRLF).
    private const string StatusJson =
        "{\r\n  \"bridge\": { \"name\": \"MCPFM Bridge\", \"version\": \"0.14.0\" },\r\n" +
        "  \"product\": { \"name\": \"Football Manager 27\", \"version\": \"27.1.1.2511875\" },\r\n" +
        "  \"unity\": \"6000.3.18f1-custom\",\r\n  \"scene\": \"b592\",\r\n  \"focused\": true,\r\n" +
        "  \"runInBackground\": true,\r\n  \"frame\": 12,\r\n  \"uiDocuments\": 7\r\n}";

    private const string LoadedSession =
        "{\"loaded\":true,\"loadedSave\":\"Real Vilanova - FM27\",\"isInvestigationSave\":false,\"loading\":false,\"warning\":null}";

    private const string DateBody = "{\"values\":{\"CurrentGameDate\":\"2028-07-11\"}}";
    private const string ContinueBody = "{\"values\":{\"State\":\"CanContinue\"}}";

    // The client adapts with the global config, as the app registers it at start.
    static StatusBridgeClientTests()
    {
        FootballManager.Api.Mappings.MapsterSetup.Ensure();
    }

    private static StatusBridgeClient ClientFor(Func<string, (HttpStatusCode, string)> plugin, OwnTeamState? ownTeam = null)
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(new Plugin(plugin)) { BaseAddress = new Uri("http://localhost:5121") });
        return new StatusBridgeClient(factory, NullLogger<StatusBridgeClient>.Instance, new GameBridge(factory, NullLogger<GameBridge>.Instance, ownTeam ?? new OwnTeamState()));
    }

    private static (HttpStatusCode, string) Ok(string body) => (HttpStatusCode.OK, body);

    private static (HttpStatusCode, string) Answer(string path, string career)
    {
        if (path.StartsWith("/status"))
        {
            return Ok(StatusBody);
        }

        if (path.StartsWith("/session"))
        {
            return Ok(LoadedSession);
        }

        if (path.StartsWith("/write-check"))
        {
            return Ok("{\"allowed\":true,\"reason\":null,\"date\":\"2028-07-11\"}");
        }

        if (path.Contains("root=continue"))
        {
            return Ok(ContinueBody);
        }

        return path.Contains("root=game") ? Ok(DateBody) : Ok(career);
    }

    [Fact]
    public async Task A_refused_connection_means_the_plugin_is_not_reachable()
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(new RefusingHandler()) { BaseAddress = new Uri("http://localhost:1") });
        var client = new StatusBridgeClient(factory, NullLogger<StatusBridgeClient>.Instance, new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState()));

        var readings = await client.ReadAsync();

        Assert.False(readings.Plugin.Reachable);
        Assert.Null(readings.Game);
        Assert.Null(readings.Save);
    }

    [Fact]
    public async Task A_loaded_save_is_read_in_full()
    {
        const string career = "{\"values\":{\"Team.Name\":\"Real Vilanova\",\"Team.NextFixture\":{\"$ref\":\"Fixture\"},\"Team.NextFixture.IsLiveMatch\":null}}";

        var readings = await ClientFor(path => Answer(path, career)).ReadAsync();

        Assert.True(readings.Plugin.Reachable);
        Assert.Equal("MCPFM Bridge", readings.Plugin.Name);
        Assert.Equal("0.13.1", readings.Plugin.Version);
        Assert.Equal("Football Manager 27", readings.Game!.Product);
        Assert.Equal("27.1.1.2511875", readings.Game.Version);
        Assert.False(readings.Game.Focused);
        Assert.Equal("Real Vilanova - FM27", readings.Save!.Name);
        Assert.Equal(new DateOnly(2028, 7, 11), readings.Date);
        Assert.Equal("Real Vilanova", readings.Team);
        Assert.Equal("CanContinue", readings.ContinueState);
        Assert.False(readings.LiveMatch);
        Assert.Empty(readings.Unanswered);
    }

    // The team and live match are read from the human team, which may be another team while a restore is pending.
    [Fact]
    public async Task While_the_users_team_cant_be_put_back_the_career_is_not_read()
    {
        const string career = "{\"values\":{\"Team.Name\":\"Other\",\"Team.NextFixture.IsLiveMatch\":null}}";
        var state = new OwnTeamState { IsLost = true };

        var readings = await ClientFor(
            path => path.Contains("root=Human") ? (HttpStatusCode.InternalServerError, "{}") : Answer(path, career),
            state).ReadAsync();

        Assert.Null(readings.Team);
        Assert.Null(readings.LiveMatch);
        Assert.Contains("the team and live match", readings.Unanswered);
        Assert.True(state.IsLost);
    }

    // A status asked after a failed restore tries it again: the warning's "ask again" has to work.
    [Fact]
    public async Task A_status_after_a_lost_team_puts_it_back_and_reads_the_career()
    {
        const string career = "{\"values\":{\"Team.Name\":\"Ituano\",\"Team.UniqueId\":1,\"Club.MainTeam.UniqueId\":1,\"Team.NextFixture.IsLiveMatch\":false}}";
        var state = new OwnTeamState { IsLost = true };

        var readings = await ClientFor(path => Answer(path, career), state).ReadAsync();

        Assert.False(state.IsLost);
        Assert.Equal("Ituano", readings.Team);
        Assert.Null(readings.TeamWarning);
    }

    // Another team is the game's current one (a read applied late): not reported as the user's, flagged for healing.
    [Fact]
    public async Task A_current_team_that_isnt_the_users_is_not_reported_and_is_flagged_for_healing()
    {
        const string career = "{\"values\":{\"Team.Name\":\"Avai\",\"Team.UniqueId\":9,\"Club.MainTeam.UniqueId\":1,\"Team.NextFixture.IsLiveMatch\":false}}";
        var state = new OwnTeamState();

        var readings = await ClientFor(path => Answer(path, career), state).ReadAsync();

        Assert.Null(readings.Team);
        Assert.Null(readings.LiveMatch);
        Assert.Contains("Avai", readings.TeamWarning);
        Assert.True(state.IsLost);
    }

    [Fact]
    public async Task The_users_team_being_current_is_reported_without_a_warning()
    {
        const string career = "{\"values\":{\"Team.Name\":\"Ituano\",\"Team.UniqueId\":1,\"Club.MainTeam.UniqueId\":1,\"Team.NextFixture.IsLiveMatch\":false}}";
        var state = new OwnTeamState();

        var readings = await ClientFor(path => Answer(path, career), state).ReadAsync();

        Assert.Equal("Ituano", readings.Team);
        Assert.Null(readings.TeamWarning);
        Assert.False(state.IsLost);
    }

    // IsDuringMatch timed out in the plugin: the fixture flag's false is not "no match", so the status says unknown.
    [Fact]
    public async Task A_plugin_that_got_no_IsDuringMatch_answer_makes_the_live_match_unknown()
    {
        const string career = "{\"values\":{\"Team.Name\":\"Real Vilanova\",\"Team.NextFixture.IsLiveMatch\":null}}";

        var readings = await ClientFor(path =>
            path.StartsWith("/write-check") ? Ok("{\"allowed\":false,\"reason\":\"x\",\"liveMatch\":false,\"duringMatchAnswered\":false,\"date\":\"2028-07-11\"}")
            : Answer(path, career)).ReadAsync();

        Assert.Null(readings.LiveMatch);
    }

    // #17: a /write-check whose live read didn't finish says liveMatch null and duringMatchAnswered false: unknown, not "no match".
    [Fact]
    public async Task A_write_check_without_a_live_answer_leaves_the_live_match_unknown()
    {
        const string career = "{\"values\":{\"Team.Name\":\"Real Vilanova\",\"Team.NextFixture.IsLiveMatch\":false}}";

        var readings = await ClientFor(path =>
            path.StartsWith("/write-check") ? Ok("{\"allowed\":false,\"reason\":\"x\",\"liveMatch\":null,\"duringMatchAnswered\":false,\"date\":\"2028-07-11\"}")
            : Answer(path, career)).ReadAsync();

        Assert.Null(readings.LiveMatch);
    }

    // Live, FM 27.1.1: the fixture's flag stayed null during a match (Continue state MatchLoading) while the plugin's
    // /write-check, reading the game's IsDuringMatch too, said true.
    [Fact]
    public async Task A_live_match_the_plugin_reports_wins_over_the_fixtures_null_flag()
    {
        const string career = "{\"values\":{\"Team.Name\":\"Real Vilanova\",\"Team.NextFixture.IsLiveMatch\":null}}";

        var readings = await ClientFor(path =>
            path.StartsWith("/write-check") ? Ok("{\"allowed\":false,\"reason\":\"x\",\"liveMatch\":true,\"date\":\"2028-07-11\"}")
            : path.Contains("root=Match") ? Ok("{\"values\":{\"MatchStatePeriod\":\"FirstHalf\",\"MatchTime\":\"25:27\"}}")
            : Answer(path, career)).ReadAsync();

        Assert.True(readings.LiveMatch);
        Assert.Equal("FirstHalf", readings.MatchPeriod);
        Assert.Equal("25:27", readings.MatchTime);
    }

    [Fact]
    public async Task A_plugin_saying_not_live_does_not_override_the_fixtures_true()
    {
        const string career = "{\"values\":{\"Team.Name\":\"Real Vilanova\",\"Team.NextFixture.IsLiveMatch\":true}}";

        var readings = await ClientFor(path =>
            path.StartsWith("/write-check") ? Ok("{\"allowed\":true,\"reason\":null,\"liveMatch\":false,\"date\":\"2028-07-11\"}")
            : Answer(path, career)).ReadAsync();

        Assert.True(readings.LiveMatch);
    }

    [Fact]
    public async Task A_plugin_without_a_live_answer_leaves_the_fixtures_reading()
    {
        const string career = "{\"values\":{\"Team.Name\":\"Real Vilanova\",\"Team.NextFixture.IsLiveMatch\":true}}";

        var readings = await ClientFor(path =>
            path.StartsWith("/write-check") ? Ok("{\"allowed\":true,\"reason\":null,\"liveMatch\":null,\"date\":\"2028-07-11\"}")
            : Answer(path, career)).ReadAsync();

        Assert.True(readings.LiveMatch);
    }

    [Fact]
    public async Task Without_a_live_match_the_match_is_not_read()
    {
        const string career = "{\"values\":{\"Team.Name\":\"Real Vilanova\",\"Team.NextFixture.IsLiveMatch\":null}}";
        var paths = new List<string>();

        var readings = await ClientFor(path =>
        {
            paths.Add(path);
            return Answer(path, career);
        }).ReadAsync();

        Assert.False(readings.LiveMatch);
        Assert.Null(readings.MatchPeriod);
        Assert.DoesNotContain(paths, path => path.Contains("root=Match"));
    }

    [Fact]
    public async Task A_live_match_whose_clock_cannot_be_read_still_counts_as_live()
    {
        const string career = "{\"values\":{\"Team.Name\":\"Real Vilanova\",\"Team.NextFixture.IsLiveMatch\":true}}";

        var readings = await ClientFor(path => path.Contains("root=Match") ? (HttpStatusCode.InternalServerError, "no") : Answer(path, career)).ReadAsync();

        Assert.True(readings.LiveMatch);
        Assert.Null(readings.MatchPeriod);
    }

    [Fact]
    public async Task A_live_match_is_the_games_true()
    {
        const string career = "{\"values\":{\"Team.Name\":\"Real Vilanova\",\"Team.NextFixture.IsLiveMatch\":true}}";

        var readings = await ClientFor(path => Answer(path, career)).ReadAsync();

        Assert.True(readings.LiveMatch);
    }

    [Fact]
    public async Task A_match_the_game_didnt_answer_for_is_unknown()
    {
        const string career = "{\"values\":{\"Team.Name\":\"Real Vilanova\",\"Team.NextFixture\":{\"$ref\":\"Fixture\"}},\"pending\":[\"Team.NextFixture.IsLiveMatch\"]}";

        var readings = await ClientFor(path => Answer(path, career)).ReadAsync();

        Assert.Null(readings.LiveMatch);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{\"$type\":\"SI.Bindable.NullReference\"}")]
    public async Task A_team_without_a_next_fixture_has_no_live_match(string fixture)
    {
        var career = "{\"values\":{\"Team.Name\":\"Real Vilanova\",\"Team.NextFixture\":" + fixture + "},\"pending\":[\"Team.NextFixture.IsLiveMatch\"]}";

        var readings = await ClientFor(path => Answer(path, career)).ReadAsync();

        Assert.False(readings.LiveMatch);
    }

    // The errored live match is unknown even when the fixture says there's none.
    [Fact]
    public async Task A_live_match_the_game_rejected_is_unknown()
    {
        const string career = "{\"values\":{\"Team.Name\":\"Real Vilanova\",\"Team.NextFixture\":null},\"errors\":{\"Team.NextFixture.IsLiveMatch\":\"rejected\"}}";

        var readings = await ClientFor(path => Answer(path, career)).ReadAsync();

        Assert.Null(readings.LiveMatch);
    }

    // An errored fixture is no proof that there is none, though its value comes back null.
    [Fact]
    public async Task A_fixture_the_game_rejected_is_not_taken_for_no_fixture()
    {
        const string career = "{\"values\":{\"Team.Name\":\"Real Vilanova\",\"Team.NextFixture\":null},\"pending\":[\"Team.NextFixture.IsLiveMatch\"],\"errors\":{\"Team.NextFixture\":\"rejected\"}}";

        var readings = await ClientFor(path => Answer(path, career)).ReadAsync();

        Assert.Null(readings.LiveMatch);
    }

    // 404 means a plugin built before /write-check: that is a refusal that says to update it. A timeout or a 5xx is
    // only unknown, and gives no advice to rebuild.
    [Fact]
    public async Task An_old_plugin_without_write_check_reports_changes_refused_with_the_update_advice()
    {
        var career = "{\"values\":{\"Team.Name\":\"Real Vilanova\",\"Team.NextFixture.IsLiveMatch\":null}}";
        var readings = await ClientFor(path => path.StartsWith("/write-check") ? (HttpStatusCode.NotFound, "Unknown endpoint.") : Answer(path, career)).ReadAsync();

        Assert.False(readings.WriteCheck!.Allowed);
        Assert.Contains("predates this API", readings.WriteCheck.Reason);
        Assert.Contains(">= 0.14.0", readings.WriteCheck.Reason);
        Assert.DoesNotContain("the write check", readings.Unanswered);
    }

    [Fact]
    public async Task A_write_check_that_fails_for_another_reason_is_unknown_not_an_old_plugin()
    {
        var career = "{\"values\":{\"Team.Name\":\"Real Vilanova\",\"Team.NextFixture.IsLiveMatch\":null}}";
        var readings = await ClientFor(path => path.StartsWith("/write-check") ? (HttpStatusCode.GatewayTimeout, "busy") : Answer(path, career)).ReadAsync();

        Assert.Null(readings.WriteCheck);
        Assert.Contains("the write check", readings.Unanswered);
    }

    [Fact]
    public async Task A_record_without_values_is_unanswered_not_a_crash()
    {
        var readings = await ClientFor(path => path.Contains("root=game") ? Ok("{\"values\":null}") : Answer(path, "{\"values\":null}")).ReadAsync();

        Assert.Null(readings.Date);
        Assert.Null(readings.Team);
        Assert.Null(readings.LiveMatch);
        Assert.Contains("the game date", readings.Unanswered);
        Assert.Contains("the team and live match", readings.Unanswered);
    }

    [Fact]
    public async Task A_read_that_fails_leaves_the_rest_standing()
    {
        var readings = await ClientFor(path => path.Contains("root=game")
            ? (HttpStatusCode.ServiceUnavailable, "The game is busy")
            : Answer(path, "{\"values\":{\"Team.Name\":\"Real Vilanova\",\"Team.NextFixture.IsLiveMatch\":null}}")).ReadAsync();

        Assert.Null(readings.Date);
        Assert.Equal("Real Vilanova", readings.Team);
        Assert.Equal("CanContinue", readings.ContinueState);
        Assert.Equal(["the game date"], readings.Unanswered);
    }

    [Fact]
    public async Task Without_a_save_the_career_isnt_asked()
    {
        var asked = new List<string>();

        var readings = await ClientFor(path =>
        {
            asked.Add(path);
            return path.StartsWith("/session")
                ? Ok("{\"loaded\":false,\"loadedSave\":null,\"isInvestigationSave\":false,\"loading\":false}")
                : Answer(path, "{}");
        }).ReadAsync();

        Assert.False(readings.Save!.Loaded);
        Assert.DoesNotContain(asked, path => path.StartsWith("/get"));
    }

    [Fact]
    public void The_status_text_splits_names_from_versions()
    {
        var (plugin, game) = StatusText.Parse(StatusBody);

        Assert.Equal(("MCPFM Bridge", "0.13.1"), (plugin.Name, plugin.Version));
        Assert.Equal(("Football Manager 27", "27.1.1.2511875", "6000.3.18f1-custom"), (game.Product, game.Version, game.Unity));
    }

    // The real plugin ends its lines with CRLF.
    [Fact]
    public void The_status_text_with_CRLF_lines_parses_the_same()
    {
        var (plugin, game) = StatusText.Parse(StatusBody.Replace("\n", "\r\n"));

        Assert.Equal(("MCPFM Bridge", "0.13.1"), (plugin.Name, plugin.Version));
        Assert.Equal("27.1.1.2511875", game.Version);
        Assert.Equal("6000.3.18f1-custom", game.Unity);
        Assert.False(game.Focused);
    }

    [Fact]
    public void The_status_json_reads_names_versions_and_focus()
    {
        var (plugin, game) = StatusText.Parse(StatusJson);

        Assert.True(plugin.Reachable);
        Assert.Equal(("MCPFM Bridge", "0.14.0"), (plugin.Name, plugin.Version));
        Assert.Equal(("Football Manager 27", "27.1.1.2511875", "6000.3.18f1-custom"), (game.Product, game.Version, game.Unity));
        Assert.True(game.Focused);
    }

    [Fact]
    public void A_status_json_with_a_byte_order_mark_still_reads_as_json()
    {
        var (plugin, game) = StatusText.Parse("﻿" + StatusJson);

        Assert.Equal(("MCPFM Bridge", "0.14.0"), (plugin.Name, plugin.Version));
        Assert.True(game.Focused);
    }

    [Fact]
    public void A_status_json_missing_fields_leaves_them_out()
    {
        var (plugin, game) = StatusText.Parse("{\"bridge\":{\"name\":\"MCPFM Bridge\"}}");

        Assert.Equal(("MCPFM Bridge", null), (plugin.Name, plugin.Version));
        Assert.Null(game.Product);
        Assert.Null(game.Focused);
    }

    [Fact]
    public void A_body_that_looks_like_json_but_is_broken_falls_back_to_the_text_parser()
    {
        var (plugin, _) = StatusText.Parse("{ not json\nbridge: MCPFM Bridge 0.13.1\n");

        Assert.Equal(("MCPFM Bridge", "0.13.1"), (plugin.Name, plugin.Version));
    }

    [Fact]
    public async Task The_client_asks_for_json_and_uses_it()
    {
        var asked = new List<string>();

        var readings = await ClientFor(path =>
        {
            asked.Add(path);
            return path.StartsWith("/status") ? Ok(StatusJson) : path.StartsWith("/session") ? Ok("{\"loaded\":false}") : Answer(path, "{}");
        }).ReadAsync();

        Assert.Contains("/status?format=json", asked);
        Assert.Equal("0.14.0", readings.Plugin.Version);
        Assert.True(readings.Game!.Focused);
    }

    // A plugin older than the parameter ignores it and answers the text (CRLF) with a 200.
    [Fact]
    public async Task An_older_plugin_answering_text_to_the_json_request_still_reads()
    {
        var readings = await ClientFor(path => path.StartsWith("/status")
            ? Ok(StatusBody.Replace("\n", "\r\n"))
            : path.StartsWith("/session") ? Ok("{\"loaded\":false}") : Answer(path, "{}")).ReadAsync();

        Assert.Equal(("MCPFM Bridge", "0.13.1"), (readings.Plugin.Name, readings.Plugin.Version));
        Assert.Equal("27.1.1.2511875", readings.Game!.Version);
        Assert.False(readings.Game.Focused);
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
