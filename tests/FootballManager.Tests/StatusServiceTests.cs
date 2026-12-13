using FootballManager.Application.Interfaces;
using FootballManager.Application.Services;
using FootballManager.Application.Status;
using FootballManager.Domain.Status;
using NSubstitute;

namespace FootballManager.Tests;

public class StatusServiceTests
{
    private readonly IStatusGameClient _client = Substitute.For<IStatusGameClient>();
    private readonly IGameIdsClient _ids = Substitute.For<IGameIdsClient>();
    private readonly StatusService _service;

    public StatusServiceTests()
    {
        _service = new StatusService(_client, _ids, KnownGameVersions.BuiltIn);
    }

    private static GameReadings Running(string version = "27.1.1.2511875", bool? liveMatch = false) => new()
    {
        Plugin = new PluginStatus { Reachable = true, Name = "MCPFM Bridge", Version = "0.13.1" },
        Game = new GameInfo { Product = "Football Manager 27", Version = version, Unity = "6000.3.18f1-custom", Focused = false },
        Save = new SaveStatus { Loaded = true, Name = "Real Vilanova - FM27" },
        Date = new DateOnly(2028, 7, 11),
        Team = "Real Vilanova",
        ContinueState = "CanContinue",
        LiveMatch = liveMatch,
        WriteCheck = new WriteStatus { Allowed = true }
    };

    private async Task<GameStatus> StatusOf(GameReadings readings)
    {
        _client.ReadAsync(Arg.Any<CancellationToken>()).Returns(readings);
        return await _service.GetStatusAsync();
    }

    [Fact]
    public async Task A_closed_game_is_a_status_not_an_error()
    {
        var status = await StatusOf(new GameReadings());

        Assert.False(status.Plugin.Reachable);
        Assert.Null(status.Game);
        Assert.Null(status.Save);
        Assert.Null(status.Career);
        Assert.Null(status.Flow);
        Assert.Null(status.Compatibility);
        Assert.False(status.Writes.Allowed);
        Assert.Contains("isn't answering", Assert.Single(status.Warnings));
    }

    [Fact]
    public async Task Without_a_save_there_is_no_career_or_flow()
    {
        var readings = Running();
        readings.Save = new SaveStatus { Loaded = false };

        var status = await StatusOf(readings);

        Assert.False(status.Save!.Loaded);
        Assert.Null(status.Career);
        Assert.Null(status.Flow);
        Assert.False(status.Writes.Allowed);
        Assert.Equal("No save is loaded.", status.Writes.Reason);
        Assert.Contains(status.Warnings, warning => warning.Contains("No save is loaded"));
    }

    [Fact]
    public async Task A_save_that_is_still_loading_is_not_read()
    {
        var readings = Running();
        readings.Save = new SaveStatus { Loaded = true, Loading = true, Name = "Real Vilanova - FM27" };

        var status = await StatusOf(readings);

        Assert.Null(status.Career);
        Assert.False(status.Writes.Allowed);
        Assert.Contains(status.Warnings, warning => warning.Contains("loading"));
    }

    [Fact]
    public async Task A_loaded_save_reports_the_career_and_flow()
    {
        var status = await StatusOf(Running());

        Assert.Equal(new DateOnly(2028, 7, 11), status.Career!.Date);
        Assert.Equal("Real Vilanova", status.Career.Team);
        Assert.Equal("CanContinue", status.Flow!.ContinueState);
        Assert.False(status.Flow.LiveMatch);
        Assert.True(status.Writes.Allowed);
        Assert.Null(status.Writes.Reason);
    }

    [Fact]
    public async Task The_fork_version_has_reads_tested_and_changes_not_tested()
    {
        var status = await StatusOf(Running("27.1.1.2511875"));

        Assert.True(status.Compatibility!.GameVersionKnown);
        Assert.True(status.Compatibility.ReadsTested);
        Assert.False(status.Compatibility.WritesTested);
        Assert.Contains(status.Warnings, warning => warning.Contains("haven't been tested"));
    }

    [Fact]
    public async Task The_original_version_has_changes_tested_and_no_warning()
    {
        var status = await StatusOf(Running("27.0.0.2493426"));

        Assert.True(status.Compatibility!.WritesTested);
        Assert.Empty(status.Warnings);
    }

    [Fact]
    public async Task An_unknown_version_warns_and_claims_nothing_tested()
    {
        var status = await StatusOf(Running("27.2.0.9999999"));

        Assert.False(status.Compatibility!.GameVersionKnown);
        Assert.False(status.Compatibility.ReadsTested);
        Assert.False(status.Compatibility.WritesTested);
        Assert.Contains(status.Warnings, warning => warning.Contains("27.2.0.9999999") && warning.Contains("tried"));
    }

    [Fact]
    public async Task A_configured_version_not_in_the_table_is_known_and_not_warned_about()
    {
        var service = new StatusService(_client, _ids, KnownGameVersions.Create(
        [
            new KnownGameVersionSettings { Version = "27.2.0.9999999", ReadsTested = true, WritesTested = true, Note = "Mine." }
        ]));
        _client.ReadAsync(Arg.Any<CancellationToken>()).Returns(Running("27.2.0.9999999"));

        var status = await service.GetStatusAsync();

        Assert.True(status.Compatibility!.GameVersionKnown);
        Assert.True(status.Compatibility.WritesTested);
        Assert.Contains("Mine.", status.Compatibility.Note);
        Assert.Empty(status.Warnings);
    }

    [Fact]
    public async Task A_configured_version_without_reads_tested_still_warns()
    {
        var service = new StatusService(_client, _ids, KnownGameVersions.Create(
            [new KnownGameVersionSettings { Version = "27.2.0.9999999" }]));
        _client.ReadAsync(Arg.Any<CancellationToken>()).Returns(Running("27.2.0.9999999"));

        var status = await service.GetStatusAsync();

        Assert.Contains(status.Warnings, warning => warning.Contains("Reads haven't been tested"));
        Assert.Contains(status.Warnings, warning => warning.Contains("Changes haven't been tested"));
    }

    [Fact]
    public async Task Configuration_problems_are_reported_as_a_warning()
    {
        var service = new StatusService(_client, _ids, KnownGameVersions.Create([new KnownGameVersionSettings()]));
        _client.ReadAsync(Arg.Any<CancellationToken>()).Returns(Running());

        var status = await service.GetStatusAsync();

        Assert.Contains(status.Warnings, warning => warning.StartsWith("KnownGameVersions configuration problems:") && warning.Contains("Version is required"));
    }

    // The status relays the plugin's own verdict (/write-check): the rule lives in the plugin, once.
    [Fact]
    public async Task The_plugins_refusal_and_its_reason_are_relayed()
    {
        var readings = Running();
        readings.WriteCheck = new WriteStatus { Allowed = false, Reason = "The game is in the state 'Processing'." };

        var status = await StatusOf(readings);

        Assert.False(status.Writes.Allowed);
        Assert.Equal("The game is in the state 'Processing'.", status.Writes.Reason);
    }

    [Fact]
    public async Task The_plugins_permission_is_relayed()
    {
        var status = await StatusOf(Running());

        Assert.True(status.Writes.Allowed);
        Assert.Null(status.Writes.Reason);
    }

    // The status does not guess from the Continue state or the live match: without the verdict it fails closed.
    [Fact]
    public async Task Without_the_plugins_verdict_changes_are_reported_refused()
    {
        var readings = Running();
        readings.WriteCheck = null;

        var status = await StatusOf(readings);

        Assert.False(status.Writes.Allowed);
        Assert.Contains("didn't say in time whether changes would be accepted", status.Writes.Reason);
        Assert.DoesNotContain("rebuild", status.Writes.Reason);
    }

    [Fact]
    public async Task Reads_the_game_didnt_answer_become_warnings_and_the_rest_stays()
    {
        var readings = Running();
        readings.Date = null;
        readings.Unanswered.Add("the game date");

        var status = await StatusOf(readings);

        Assert.Null(status.Career!.Date);
        Assert.Equal("Real Vilanova", status.Career.Team);
        Assert.Contains(status.Warnings, warning => warning.Contains("the game date"));
    }

    [Fact]
    public async Task A_current_team_that_isnt_the_users_is_a_warning()
    {
        var readings = Running();
        readings.Team = null;
        readings.TeamWarning = "The game's current team is Avai, not the user's own.";

        var status = await StatusOf(readings);

        Assert.Null(status.Career!.Team);
        Assert.Contains("The game's current team is Avai, not the user's own.", status.Warnings);
    }

    [Fact]
    public async Task The_plugins_own_session_warning_is_passed_on()
    {
        var readings = Running();
        readings.SaveWarning = "The investigation save is loaded.";

        var status = await StatusOf(readings);

        Assert.Contains("The investigation save is loaded.", status.Warnings);
    }

    [Fact]
    public async Task A_reachable_plugin_with_an_unreadable_version_claims_nothing_tested()
    {
        var readings = Running();
        readings.Game!.Version = null;

        var status = await StatusOf(readings);

        Assert.False(status.Compatibility!.GameVersionKnown);
        Assert.False(status.Compatibility.WritesTested);
        Assert.Equal("version unreadable", status.Compatibility.Note);
        Assert.Contains(status.Warnings, warning => warning.Contains("version couldn't be read"));
    }

    [Fact]
    public async Task A_save_session_that_couldnt_be_read_is_not_reported_as_no_save()
    {
        var readings = Running();
        readings.Save = null;
        readings.Unanswered.Add("the save session");

        var status = await StatusOf(readings);

        Assert.False(status.Writes.Allowed);
        Assert.Equal("The save session couldn't be read.", status.Writes.Reason);
    }

    [Fact]
    public void A_busy_game_is_answered_without_reading_it()
    {
        var status = _service.BusyStatus();

        Assert.Null(status.Plugin.Reachable);
        Assert.Null(status.Career);
        Assert.Null(status.Flow);
        Assert.False(status.Writes.Allowed);
        Assert.Equal("Another request to the game is in progress; try again shortly.", Assert.Single(status.Warnings));
        _client.DidNotReceiveWithAnyArgs().ReadAsync(default);
    }

    private static IdReport Report(params IdCheck[] checks) =>
        new() { Summary = IdReport.SummaryOf(checks), Checks = [.. checks] };

    private static IdCheck Check(string name, IdState state) => new() { Name = name, State = state };

    [Fact]
    public async Task Ids_that_match_the_games_names_are_summed_up_as_ok_without_a_warning()
    {
        _ids.CheckAsync(false, Arg.Any<CancellationToken>()).Returns(Report(Check("EventFmxDoAction", IdState.Ok)));

        var status = await StatusOf(Running("27.0.0.2493426"));

        Assert.Equal("ok", status.Compatibility!.Ids);
        Assert.Empty(status.Compatibility.IdProblems!);
        Assert.Empty(status.Warnings);
    }

    [Fact]
    public async Task A_renumbered_id_is_named_and_warned_about()
    {
        _ids.CheckAsync(false, Arg.Any<CancellationToken>()).Returns(Report(
            Check("PersonTerminateTrial", IdState.Different), Check("Date", IdState.Ok), Check("Holidays", IdState.Unverifiable)));

        var status = await StatusOf(Running("27.0.0.2493426"));

        Assert.Equal("divergent", status.Compatibility!.Ids);
        Assert.Equal(["PersonTerminateTrial: Different"], status.Compatibility.IdProblems);
        Assert.Contains(status.Warnings, warning => warning.Contains("differently"));
    }

    [Fact]
    public async Task Ids_the_plugin_couldnt_be_asked_about_are_unverified()
    {
        _ids.CheckAsync(false, Arg.Any<CancellationToken>()).Returns(Report(Check("Date", IdState.NotChecked)));

        var status = await StatusOf(Running("27.0.0.2493426"));

        Assert.Equal("unverified", status.Compatibility!.Ids);
        Assert.Equal(["Date: NotChecked"], status.Compatibility.IdProblems);
        Assert.Contains(status.Warnings, warning => warning.Contains("couldn't be checked"));
    }

    [Fact]
    public async Task A_status_with_no_answer_about_ids_leaves_them_out()
    {
        var status = await StatusOf(Running());

        Assert.Null(status.Compatibility!.Ids);
        Assert.Null(status.Compatibility.IdProblems);
    }

    [Fact]
    public async Task The_compatibility_report_asks_the_game_again_and_lists_the_tested_versions()
    {
        _client.ReadAsync(Arg.Any<CancellationToken>()).Returns(Running());
        _ids.CheckAsync(true, Arg.Any<CancellationToken>()).Returns(Report(Check("Date", IdState.Ok)));

        var report = await _service.GetCompatibilityAsync();

        Assert.Equal("27.1.1.2511875", report.Game!.Version);
        Assert.Equal("0.13.1", report.PluginVersion);
        Assert.Equal("ok", report.Ids!.Summary);
        Assert.Contains(report.TestedVersions, known => known.Version == "27.1.1.2511875");
        await _ids.Received(1).CheckAsync(true, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task The_compatibility_report_of_a_closed_game_has_no_ids_and_doesnt_ask_for_them()
    {
        _client.ReadAsync(Arg.Any<CancellationToken>()).Returns(new GameReadings());

        var report = await _service.GetCompatibilityAsync();

        Assert.Null(report.Ids);
        Assert.Null(report.Compatibility);
        await _ids.DidNotReceiveWithAnyArgs().CheckAsync(default, default);
    }

    [Fact]
    public async Task A_failure_checking_the_ids_leaves_them_out_of_the_status_with_a_warning()
    {
        _ids.CheckAsync(false, Arg.Any<CancellationToken>()).Returns<Task<IdReport?>>(_ => throw new InvalidOperationException("boom"));

        var status = await StatusOf(Running("27.0.0.2493426"));

        Assert.Null(status.Compatibility!.Ids);
        Assert.Contains(status.Warnings, warning => warning.Contains("couldn't be checked") && warning.Contains("boom"));
        Assert.True(status.Writes.Allowed);
    }

    [Fact]
    public async Task A_failure_checking_the_ids_leaves_them_out_of_the_report()
    {
        _client.ReadAsync(Arg.Any<CancellationToken>()).Returns(Running());
        _ids.CheckAsync(true, Arg.Any<CancellationToken>()).Returns<Task<IdReport?>>(_ => throw new InvalidOperationException("boom"));

        var report = await _service.GetCompatibilityAsync();

        Assert.Null(report.Ids);
        Assert.Contains(report.Warnings, warning => warning.Contains("boom"));
    }
}
