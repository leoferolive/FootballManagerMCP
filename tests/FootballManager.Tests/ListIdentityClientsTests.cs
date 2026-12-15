using System.Net;
using FootballManager.Application.Exceptions;
using FootballManager.Domain.Competitions;
using FootballManager.Domain.Players;
using FootballManager.Domain.Scouting;
using FootballManager.Infrastructure.Clients;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FootballManager.Tests;

// The anomaly rule of the squad read (see ReadsWhileProcessingTests) for the other list reads: a row without the field
// that says which row it is means the game may be busy processing. Only then is the Continue state read: busy fails the
// read, a few such rows are labelled by their id (or left out without one) with a warning, most of them fail it, and a
// healthy read asks nothing more.
public class ListIdentityClientsTests
{
    static ListIdentityClientsTests()
    {
        FootballManager.Infrastructure.Mappings.MapsterSetup.Ensure();
    }

    private const string Empty = "{}";

    private static string SourcePath([System.Runtime.CompilerServices.CallerFilePath] string path = "") => path;

    // ---- inbox: the message's title, labelled by its id

    private const string InboxList = "HumanPortalFilteredMessages";

    private static string Message(int id, string? title = "Hello") =>
        "{\"UniqueId\":" + id + (title is null ? "" : ",\"NewsTitleString\":\"" + title + "\"") + "}";

    [Fact]
    public async Task Inbox_messages_without_a_title_while_the_game_processes_fail_as_busy()
    {
        var game = new Game("Processing").Lists((InboxList, [Message(1), Message(2, null)]));

        var exception = await Assert.ThrowsAsync<GameUnavailableException>(() => Inbox(game).GetInboxAsync(false, 0, 10, false));

        Assert.Contains("Processing", exception.Message);
        Assert.Contains("messages without a title", exception.Message);
        Assert.Equal(1, game.ContinueReads);
    }

    [Fact]
    public async Task A_few_inbox_messages_without_a_title_are_labelled_or_left_out_with_a_warning()
    {
        var game = new Game("CanContinue").Lists((InboxList, [Message(1), Message(2, "Two"), Message(3, "Three"), Message(9, null), Empty]));

        var inbox = await Inbox(game).GetInboxAsync(false, 0, 10, false);

        Assert.Equal(["Hello", "Two", "Three", "message 9"], inbox.Messages.Select(m => m.Title));
        Assert.Equal(2, inbox.Warnings!.Count);
        Assert.Contains("message 9", inbox.Warnings[0]);
        Assert.Contains("1 message(s) without a name or id", inbox.Warnings[1]);
    }

    [Fact]
    public async Task Inbox_messages_carry_the_card_type_and_the_answer_already_given()
    {
        // Messages as the game answered in the test copy (Fixtures/Inbox): two still open to answers, three answered.
        var path = Path.Combine(Path.GetDirectoryName(SourcePath())!, "Fixtures", "Inbox", "messages-with-replies.json");
        using var captured = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path, System.Text.Encoding.UTF8));
        var rows = captured.RootElement.GetProperty("items").EnumerateArray().Select(item => item.GetRawText()).ToArray();
        var game = new Game("CanContinue").Lists((InboxList, rows));

        var inbox = await Inbox(game).GetInboxAsync(false, 0, 10, false);

        var open = inbox.Messages.Single(m => m.Id == 1900131);
        Assert.True(open.CanReply);
        Assert.Equal(116, open.ActionType);
        Assert.Null(open.LatestResponse);

        var answered = inbox.Messages.Where(m => m.HasReplied).ToList();
        Assert.NotEmpty(answered);
        Assert.All(answered, m => Assert.False(string.IsNullOrEmpty(m.LatestResponse)));
        Assert.Contains(answered, m => m.LatestResponse == "Discutiu o assunto com Hugo Brandt.");
    }

    [Fact]
    public async Task A_message_the_game_waits_on_is_flagged_must_reply()
    {
        var game = new Game("CanContinue").Lists((InboxList,
        [
            "{\"UniqueId\":1,\"NewsTitleString\":\"Squad\",\"SpeakTo.Actions.HasRequiredAction\":true}",
            "{\"UniqueId\":2,\"NewsTitleString\":\"News\",\"SpeakTo.Actions.HasRequiredAction\":false}",
            Message(3)
        ]));

        var inbox = await Inbox(game).GetInboxAsync(false, 0, 10, false);

        Assert.Equal([true, false, false], inbox.Messages.Select(m => m.MustReply));
    }

    [Fact]
    public async Task A_healthy_inbox_read_never_asks_the_continue_state()
    {
        var game = new Game("Processing").Lists((InboxList, [Message(1), Message(2, "Two")]));

        var inbox = await Inbox(game).GetInboxAsync(false, 0, 10, false);

        Assert.Equal(2, inbox.Messages.Count);
        Assert.Null(inbox.Warnings);
        Assert.Equal(0, game.ContinueReads);
    }

    // ---- teams: a team list's names (kept whole, by place), a team's fixtures

    private const string LeagueTeams = "Division.TeamList";

    [Fact]
    public async Task A_team_list_while_the_game_processes_fails_as_busy()
    {
        var game = new Game("Processing").Lists((LeagueTeams, ["""{"UniqueId":1,"Name":"A"}""", """{"UniqueId":2}"""]));

        var exception = await Assert.ThrowsAsync<GameUnavailableException>(() => Teams(game).GetTeamsAsync());

        Assert.Contains("teams of a competition without a name", exception.Message);
        Assert.Contains("Processing", exception.Message);
    }

    [Fact]
    public async Task A_few_teams_without_a_name_are_labelled_by_their_id_and_logged()
    {
        var logger = new RecordingLogger<GameBridge>();
        var game = new Game("CanContinue").Lists((LeagueTeams, [
            """{"UniqueId":1,"Name":"A"}""", """{"UniqueId":2,"Name":"B"}""", """{"UniqueId":3,"Name":"C"}""", """{"UniqueId":9}""", Empty]));

        var teams = await Teams(game, logger).GetTeamsAsync();

        Assert.Equal(["A", "B", "C", "team 9"], teams.Select(t => t.Name));
        Assert.Equal(2, logger.Entries.Count(entry => entry.Level == LogLevel.Warning));
    }

    [Fact]
    public async Task Blank_fixtures_of_a_team_season_while_the_game_processes_fail_as_busy()
    {
        var game = new Game("Processing")
            .Lists((LeagueTeams, ["""{"UniqueId":1,"Name":"A"}"""]), ("[0].FixtureList", [Empty, Empty, Empty]));

        var exception = await Assert.ThrowsAsync<GameUnavailableException>(() => Teams(game).GetSeasonAsync(1, []));

        Assert.Contains("3 of 3 fixtures of A without a date, a competition or teams", exception.Message);
    }

    [Fact]
    public async Task A_peer_squad_with_one_nameless_player_fails_even_when_the_game_is_idle()
    {
        var game = new Game("CanContinue")
            .Lists((LeagueTeams, ["""{"UniqueId":1,"Name":"A"}"""]), ("[0].Players", ["""{"UniqueId":5,"Name":"X"}""", """{"UniqueId":6,"Name":"Y"}""", """{"UniqueId":7}"""]));

        var exception = await Assert.ThrowsAsync<GameUnavailableException>(() => Teams(game).GetSquadAsync(1));

        Assert.Contains("1 of 3 players of A without a name", exception.Message);
    }

    [Fact]
    public async Task A_team_season_names_a_nameless_player_by_his_id_when_the_game_is_idle()
    {
        var game = new Game("CanContinue")
            .Lists((LeagueTeams, ["""{"UniqueId":1,"Name":"A"}"""]), ("[0].FixtureList", []), ("[0].Players", [Sourced(1, """{"UniqueId":5,"Name":"X"}"""), Sourced(2, """{"UniqueId":6,"Name":"Y"}"""), Sourced(3, """{"UniqueId":7}""")]));

        var season = await Teams(game).GetSeasonAsync(1, []);

        Assert.Equal(["X", "Y", "player 7"], season.Squad.Select(p => p.Name));
    }

    [Fact]
    public async Task A_healthy_team_season_never_asks_the_continue_state()
    {
        var game = new Game("Processing")
            .Lists((LeagueTeams, ["""{"UniqueId":1,"Name":"A"}"""]), ("[0].FixtureList", ["""{"FixtureDate":"2028-07-11","Competition.Name":"Liga"}"""]));

        var season = await Teams(game).GetSeasonAsync(1, []);

        Assert.Equal("A", season.TeamName);
        Assert.Equal(0, game.ContinueReads);
    }

    // ---- scouting: focuses (name), scouted players (name), shortlists (name, by place)

    private const string Focuses = "RecruitmentFocusesList";

    [Fact]
    public async Task Focuses_without_a_name_while_the_game_processes_fail_as_busy()
    {
        var game = new Game("Processing").Lists((Focuses, ["""{"UniqueId":1,"Name":"Wingers"}""", """{"UniqueId":2}"""]));

        var exception = await Assert.ThrowsAsync<GameUnavailableException>(() => Scouting(game).GetFocusesAsync());

        Assert.Contains("recruitment focuses without a name", exception.Message);
    }

    [Fact]
    public async Task A_focus_with_an_id_but_no_name_is_labelled_and_one_with_neither_is_left_out()
    {
        var game = new Game("CanContinue").Lists((Focuses, [
            """{"UniqueId":1,"Name":"A"}""", """{"UniqueId":2,"Name":"B"}""", """{"UniqueId":3,"Name":"C"}""", """{"UniqueId":9}""", Empty]));

        var focuses = await Scouting(game).GetFocusesAsync();

        Assert.Equal(["A", "B", "C", "focus 9"], focuses.Select(f => f.Name));
    }

    [Fact]
    public async Task Shortlists_without_a_name_are_labelled_by_their_place_or_fail_when_busy()
    {
        var shortlists = (string[] rows) => "{\"values\":{\"HumanShortlists\":[" + string.Join(',', rows) + "]}}";
        string[] rows = ["""{"DisplayString":"A","Index":0}""", """{"DisplayString":"B","Index":1}""", """{"DisplayString":"C","Index":2}""", """{"Index":3}"""];

        var idle = new Game("CanContinue").Record("HumanShortlists", shortlists(rows));
        var lists = await Scouting(idle).GetShortlistsAsync();
        Assert.Equal(["A", "B", "C", "shortlist 3"], lists.Select(l => l.Name));

        var busy = new Game("Processing").Record("HumanShortlists", shortlists(rows));
        await Assert.ThrowsAsync<GameUnavailableException>(() => Scouting(busy).GetShortlistsAsync());
    }

    [Fact]
    public async Task Scouted_players_without_a_name_while_the_game_processes_fail_as_busy()
    {
        var game = new Game("Processing").Lists(("ScoutingCentreActions.Players", ["""{"UniqueId":1,"Name":"A"}""", """{"UniqueId":2}"""]));

        var exception = await Assert.ThrowsAsync<GameUnavailableException>(
            () => Scouting(game).GetPlayersAsync(ScoutingSource.Recommendations, null, FocusPool.Recommended, [], false, false));

        Assert.Contains("scouted players without a name", exception.Message);
    }

    [Fact]
    public async Task A_few_scouted_players_without_a_name_are_labelled_or_left_out_with_a_warning()
    {
        var game = new Game("CanContinue").Lists(("ScoutingCentreActions.Players", [
            """{"UniqueId":1,"Name":"A"}""", """{"UniqueId":2,"Name":"B"}""", """{"UniqueId":3,"Name":"C"}""", """{"UniqueId":9}""", Empty]));

        var page = await Scouting(game).GetPlayersAsync(ScoutingSource.Recommendations, null, FocusPool.Recommended, [], false, false);

        Assert.Equal(["A", "B", "C", "player 9"], page.Players.Select(p => p.Name));
        Assert.Equal(2, page.Warnings!.Count);
    }

    [Fact]
    public async Task A_player_read_by_place_without_a_name_keeps_the_warning_for_the_caller()
    {
        var game = new Game("CanContinue").Lists(("ScoutingCentreActions.Players", [
            """{"UniqueId":1,"Name":"A"}""", """{"UniqueId":2,"Name":"B"}""", """{"UniqueId":3,"Name":"C"}""", """{"UniqueId":9}"""]));
        ScoutedPlace[] places = [new(0, 1), new(1, 2), new(2, 3), new(3, 9)];

        var page = await Scouting(game).GetPlayersAsync(
            ScoutingSource.Recommendations, null, FocusPool.Recommended, [], false, false, places: places);

        Assert.Equal(["A", "B", "C", "player 9"], page.Players.Select(p => p.Name));
        Assert.Single(page.Warnings!);
    }

    // The scouts' wage range keeps the game's raw sort values and, when asked for, the contract comes too (#116).
    [Fact]
    public async Task A_scouted_player_comes_with_his_wage_range_and_his_contract_when_asked_for()
    {
        var game = new Game("CanContinue").Lists(("ScoutingCentreActions.Players", [
            "{\"UniqueId\":1,\"Name\":\"A\",\"ScoutedMinWage\":{\"SortValue\":1270,\"DisplayValue\":\"34,2m R$ p/m\"},\"ScoutedMaxWage\":{\"SortValue\":1671,\"DisplayValue\":\"45m R$ p/m\"}," +
            "\"ContextContractWeeklyWage\":{\"DisplayValue\":\"18m R$ p/m\",\"PropertyValue\":672},\"FullContract.Wage\":{\"DisplayValue\":\"18m R$ p/m\",\"SortValue\":672},\"FullContract.EndDate\":\"2028-12-31\",\"FullContract.HasEndDate\":true}"]));

        var page = await Scouting(game).GetPlayersAsync(
            ScoutingSource.Recommendations, null, FocusPool.Recommended, [], false, false, stats: new ScoutedStatsRead([], WithContract: true));

        var player = Assert.Single(page.Players);
        Assert.Equal(1270, player.MinWage!.Amount);
        Assert.Equal(1671, player.MaxWage!.Amount);
        Assert.Equal("34,2m R$ p/m - 45m R$ p/m", player.Wage);
        Assert.Equal(672, player.Contract!.Wage!.Amount);
        Assert.Equal("2028-12-31", player.Contract.EndDate);
        Assert.False(player.ClubWageUnanswered);

        // A wage the scouts don't know comes as the largest integer with the text "-": unknown, never a wage.
        var hidden = new Game("CanContinue").Lists(("ScoutingCentreActions.Players", [
            "{\"UniqueId\":2,\"Name\":\"B\",\"ScoutedMinWage\":{\"SortValue\":2147483647,\"DisplayValue\":\"-\"},\"ScoutedMaxWage\":{\"SortValue\":2147483647,\"DisplayValue\":\"-\"}}"]));
        var unknown = Assert.Single((await Scouting(hidden).GetPlayersAsync(
            ScoutingSource.Recommendations, null, FocusPool.Recommended, [], false, false, stats: new ScoutedStatsRead([], WithContract: true))).Players);
        Assert.Null(unknown.MinWage);
        Assert.Null(unknown.MaxWage);

        var without = await Scouting(game).GetPlayersAsync(ScoutingSource.Recommendations, null, FocusPool.Recommended, [], false, false);
        Assert.Null(Assert.Single(without.Players).Contract);
    }

    [Fact]
    public async Task A_healthy_scouted_players_read_never_asks_the_continue_state()
    {
        var game = new Game("Processing").Lists(("ScoutingCentreActions.Players", ["""{"UniqueId":1,"Name":"A"}"""]));

        var page = await Scouting(game).GetPlayersAsync(ScoutingSource.Recommendations, null, FocusPool.Recommended, [], false, false);

        Assert.Null(page.Warnings);
        Assert.Equal(0, game.ContinueReads);
    }

    // ---- scouting editor: a team's players (name; a peer pool, so any nameless one fails)

    [Fact]
    public async Task A_team_scouting_read_with_a_nameless_player_fails_and_names_the_team()
    {
        var game = new Game("CanContinue")
            .Lists((LeagueTeams, ["""{"UniqueId":1,"Name":"A"}"""]), ("[0].Players", ["""{"UniqueId":5,"Name":"X"}""", """{"UniqueId":6}"""]));
        var bridge = game.Bridge();
        var teams = new TeamsBridgeClient(bridge, new GameVocabulary(bridge), new DatabaseSearchBridgeClient(bridge, new SearchedRecords()));
        var editor = new ScoutingEditorBridgeClient(
            bridge, Substitute.For<FootballManager.Application.Interfaces.IScoutingGameClient>(), new RemovedFocusLog(), new SearchPositions(),
            new DatabaseSearchBridgeClient(bridge, new SearchedRecords()), teams, new CompetitionPlaces(),
            new GameIds(bridge, new ResolvedIdsCache(), NullLogger<GameIds>.Instance, TimeProvider.System));

        var exception = await Assert.ThrowsAsync<GameUnavailableException>(() => editor.GetTeamPlayersAsync(1));

        Assert.Contains("1 of 2 players of A without a name", exception.Message);
    }

    // Live 2026-12-07: Solari was in the player search (ST 18-28), but this process had never listed it (no place kept), so
    // he went unplaced; the search's selector by id finds him with one read.
    [Fact]
    public async Task A_player_in_the_search_that_this_process_never_listed_is_found_by_his_id_and_kept_with_his_place()
    {
        var game = new Game("CanContinue").Record(
            "PersonList[UniqueId=2000100207]", """{"values":{"UniqueId":2000100207,"Name":"Maximiliano Solari"}}""");
        var bridge = game.Bridge();
        var teams = new TeamsBridgeClient(bridge, new GameVocabulary(bridge), new DatabaseSearchBridgeClient(bridge, new SearchedRecords()));
        var scouting = Substitute.For<FootballManager.Application.Interfaces.IScoutingGameClient>();
        scouting.GetFocusesAsync(Arg.Any<CancellationToken>()).Returns([]);
        var editor = new ScoutingEditorBridgeClient(
            bridge, scouting, new RemovedFocusLog(), new SearchPositions(),
            new DatabaseSearchBridgeClient(bridge, new SearchedRecords()), teams, new CompetitionPlaces(),
            new GameIds(bridge, new ResolvedIdsCache(), NullLogger<GameIds>.Instance, TimeProvider.System));

        var places = await ((IPlayerPlaces)editor).PlacesOfAsync([2000100207]);

        var place = Assert.Single(places).Value;
        Assert.Equal("HumanPersonSearch.PersonList[UniqueId=2000100207]", place.Path);
        Assert.Equal(1, place.SearchType);
    }

    // Live 2026-12-07: the search's list is built lazily; the first read by id answered "nothing has UniqueId", the next one
    // a moment later found him. That answer is asked again once.
    [Fact]
    public async Task A_player_the_search_lists_only_on_the_second_read_by_id_is_found()
    {
        var game = new Game("CanContinue")
            .Record("PersonList[UniqueId=2000100207]", """{"values":{"UniqueId":2000100207,"Name":"Maximiliano Solari"}}""")
            .FailWith400("PersonList[UniqueId=2000100207]", "'HumanPersonSearch.PersonList' is empty: nothing has UniqueId '2000100207'.", times: 1);
        var editor = Editor(game.Bridge());

        var places = await ((IPlayerPlaces)editor).PlacesOfAsync([2000100207]);

        Assert.Equal("HumanPersonSearch.PersonList[UniqueId=2000100207]", Assert.Single(places).Value.Path);
        Assert.Equal(2, game.ReadsOf("PersonList[UniqueId=2000100207]"));
    }

    [Fact]
    public async Task A_player_the_search_never_lists_is_asked_for_by_id_only_twice_and_not_found()
    {
        var game = new Game("CanContinue")
            .FailWith400("PersonList[UniqueId=2000100207]", "'HumanPersonSearch.PersonList' is empty: nothing has UniqueId '2000100207'.", times: int.MaxValue);
        var editor = Editor(game.Bridge());

        var places = await ((IPlayerPlaces)editor).PlacesOfAsync([2000100207]);

        Assert.Empty(places);
        Assert.Equal(2, game.ReadsOf("PersonList[UniqueId=2000100207]"));
    }

    // The #171 fallback is reached through the interface: a signature drift would fall back to its default (null).
    [Fact]
    public async Task A_player_the_game_search_box_holds_has_a_place_there_through_the_places_interface()
    {
        var game = new Game("CanContinue").Record("Results[0].RowData", """{"values":{"UniqueId":55,"Name":"Ewerthon"}}""");
        var bridge = game.Bridge();
        var searched = new SearchedRecords();
        searched.Remember(FootballManager.Domain.Database.DatabaseRecordKind.Player, 55, new SearchedPlace("ewerthon", 0, "RowData"));
        var editor = Editor(bridge, searched);

        var place = await ((IPlayerPlaces)editor).PlaceInDatabaseSearchAsync(55);

        Assert.NotNull(place);
        Assert.Contains("RowData", place.Path, StringComparison.Ordinal);
        Assert.Null(await ((IPlayerPlaces)editor).PlaceInDatabaseSearchAsync(56));
    }

    private static ScoutingEditorBridgeClient Editor(GameBridge bridge, SearchedRecords? searched = null)
    {
        searched ??= new SearchedRecords();
        var teams = new TeamsBridgeClient(bridge, new GameVocabulary(bridge), new DatabaseSearchBridgeClient(bridge, searched));
        var scouting = Substitute.For<FootballManager.Application.Interfaces.IScoutingGameClient>();
        scouting.GetFocusesAsync(Arg.Any<CancellationToken>()).Returns([]);
        return new ScoutingEditorBridgeClient(
            bridge, scouting, new RemovedFocusLog(), new SearchPositions(),
            new DatabaseSearchBridgeClient(bridge, searched), teams, new CompetitionPlaces(),
            new GameIds(bridge, new ResolvedIdsCache(), NullLogger<GameIds>.Instance, TimeProvider.System));
    }

    // ---- database search: a result's name (kept by place)

    private static Game SearchGame(string state, params string[] rows) => new Game(state)
        .Record("SearchIsFinished", """{"values":{"Name":"john","SearchIsFinished":true}}""")
        .Lists(("Search.Results", rows));

    [Fact]
    public async Task Database_search_results_without_a_name_while_the_game_processes_fail_as_busy()
    {
        var game = SearchGame("Processing", """{"Name":"John","DatabaseRecordType":1}""", """{"DatabaseRecordType":1}""");

        var exception = await Assert.ThrowsAsync<GameUnavailableException>(() => Search(game).SearchAsync("john", [], 10));

        Assert.Contains("search results without a name", exception.Message);
    }

    [Fact]
    public async Task A_database_search_result_without_a_name_or_id_is_left_out_when_the_game_is_idle()
    {
        var game = SearchGame(
            "CanContinue", """{"Name":"A","DatabaseRecordType":1}""", """{"Name":"B","DatabaseRecordType":1}""", """{"Name":"C","DatabaseRecordType":1}""",
            Empty, """{"Name":"D","DatabaseRecordType":1}""");

        var result = await Search(game).SearchAsync("john", [], 10);

        Assert.Equal(["A", "B", "C", "D"], result.Results.Select(r => r.Name));
    }

    [Fact]
    public async Task Database_search_remembers_the_place_of_a_result_after_a_row_before_it_is_dropped()
    {
        var game = SearchGame(
            "CanContinue", """{"Name":"A","DatabaseRecordType":1,"RowData.IsPlayer":true,"RowData.UniqueId":1}""", """{"Name":"B","DatabaseRecordType":1,"RowData.IsPlayer":true,"RowData.UniqueId":2}""",
            """{"Name":"C","DatabaseRecordType":1,"RowData.IsPlayer":true,"RowData.UniqueId":3}""", Empty,
            """{"Name":"D","DatabaseRecordType":1,"RowData.IsPlayer":true,"RowData.UniqueId":4}""");
        var searched = new SearchedRecords();

        var result = await new DatabaseSearchBridgeClient(game.Bridge(), searched).SearchAsync("john", [], 10);

        Assert.Equal(["A", "B", "C", "D"], result.Results.Select(r => r.Name));
        var kind = result.Results[^1].Kind;
        Assert.Equal(4, searched.Of(kind, 4)!.Position);
    }

    // ---- competitions: a competition's name (kept whole, by place)

    private const string Nations = "PlayableNations";

    [Fact]
    public async Task Competitions_without_a_name_while_the_game_processes_fail_as_busy()
    {
        var game = new Game("Processing").Lists(
            (Nations, ["""{"Name":"Brasil"}"""]), ("PlayableLeagues", ["""{"UniqueId":1,"Name":"Serie A"}""", """{"UniqueId":2}"""]));

        var exception = await Assert.ThrowsAsync<GameUnavailableException>(() => Competitions(game).GetCompetitionsAsync());

        Assert.Contains("competitions without a name", exception.Message);
    }

    [Fact]
    public async Task A_competition_with_an_id_but_no_name_is_labelled_by_it()
    {
        var game = new Game("CanContinue").Lists(
            (Nations, ["""{"Name":"Brasil"}"""]),
            ("PlayableLeagues", ["""{"UniqueId":1,"Name":"A"}""", """{"UniqueId":2,"Name":"B"}""", """{"UniqueId":3,"Name":"C"}""", """{"UniqueId":9}"""]));

        var competitions = await Competitions(game).GetCompetitionsAsync();

        Assert.Contains(competitions, c => c.Name == "competition 9");
        Assert.Equal(1, game.ContinueReads);
    }

    [Fact]
    public async Task A_short_competition_list_with_one_row_named_by_its_id_does_not_fail_and_nations_share_one_probe()
    {
        var game = new Game("CanContinue").Lists(
            (Nations, ["""{"Name":"Brasil"}""", """{"Name":"Chile"}""", """{"Name":"Peru"}"""]), ("PlayableLeagues", ["""{"UniqueId":9}"""]));

        var competitions = await Competitions(game).GetCompetitionsAsync();

        Assert.Contains(competitions, c => c.Name == "competition 9");
        Assert.Equal(1, game.ContinueReads);
    }

    [Fact]
    public async Task A_stat_table_with_rows_without_a_player_while_the_game_processes_fails_as_busy()
    {
        var game = new Game("Processing")
            .Lists(("PlayableNations", ["""{"Name":"Brasil"}"""]), ("PlayableLeagues", ["""{"UniqueId":1,"Name":"A"}"""]), (".Rows", [Empty, Empty]));
        var client = Competitions(game);
        await client.GetCompetitionsAsync();

        var exception = await Assert.ThrowsAsync<GameUnavailableException>(() => client.GetStatTableAsync(1, CompetitionStat.Goals));

        Assert.Contains("rows of the table without a player", exception.Message);
    }

    // ---- a competition's squads: read again when a row is unanswered, and what is still unanswered is counted

    [Fact]
    public async Task A_leagues_squads_are_read_again_when_a_row_is_unanswered_and_what_stays_unanswered_is_counted()
    {
        var game = new Game("CanContinue")
            .Record("Club.MainTeam.Division", """{"values":{"UniqueId":77,"Name":"Liga"}}""")
            .Lists(("TeamList", ["""{"UniqueId":5,"Name":"Bangor"}""", """{"Name":"No id"}"""]))
            .Lists((".Players", [
                """{"UniqueId":10,"Name":"A","PositionCombined":4680,"FullContract.EndDate":"2030-06-30","FullContract.HasEndDate":true}""",
                """{"Name":"No id"}"""]));
        var places = new CompetitionPlaces();
        var bridge = game.Bridge();
        var client = new CompetitionsBridgeClient(bridge, new GameVocabulary(bridge), places);

        var read = await client.GetSquadsAsync(77);

        Assert.Equal(1, read.TeamsLeftOut);
        var squad = Assert.Single(read.Teams);
        Assert.Equal((5, "Bangor"), (squad.TeamId, squad.TeamName));
        Assert.Equal("A", Assert.Single(squad.Players).Name);
        Assert.Equal(1, squad.PlayersLeftOut);
        Assert.Equal(2, game.ReadsOf(".Players"));
        Assert.Equal("Club.MainTeam.Division.TeamList[0].Players[UniqueId=10]", places.Of(10)!.Path);
        Assert.Null(places.Of(0));
    }

    // ---- matches: the fixtures' identity (a date, a competition or teams)

    private const string Fixtures = "Team.FixtureList";

    [Fact]
    public async Task Blank_fixtures_while_the_game_processes_fail_as_busy()
    {
        var game = new Game("Processing").Lists((Fixtures, ["""{"FixtureDate":"2028-07-11","Competition.Name":"Liga"}""", Empty]));

        var exception = await Assert.ThrowsAsync<GameUnavailableException>(() => Matches(game).GetFixturesAsync());

        Assert.Contains("fixtures without a date, a competition or teams", exception.Message);
    }

    [Fact]
    public async Task A_few_blank_fixtures_are_left_out_and_one_still_to_be_arranged_is_not_an_anomaly()
    {
        var game = new Game("CanContinue").Lists((Fixtures, [
            """{"FixtureDate":"2028-07-11","Competition.Name":"Liga"}""", """{"Competition.Name":"Cup","HomeTeam.Name":"A","AwayTeam.Name":"B"}""",
            """{"FixtureDate":"2028-07-18","Competition.Name":"Liga"}""", Empty]));

        var fixtures = await Matches(game).GetFixturesAsync();

        Assert.Equal(2, fixtures.Fixtures.Count);
        Assert.Equal(1, game.ContinueReads);
    }

    // Issue 167: after an autosave the list came back with most fixtures lacking a date (the game no longer reported Saving),
    // and the season was answered short (11 played of 53) without a word.
    [Fact]
    public async Task Most_fixtures_without_a_date_while_the_game_is_idle_fail_instead_of_answering_a_short_season()
    {
        var dated = Enumerable.Range(1, 3).Select(day => $$$"""{"FixtureDate":"2028-07-0{{{day}}}","Competition.Name":"Liga","HasResult":true}""");
        var undated = Enumerable.Repeat("""{"Competition.Name":"Liga","HomeTeam.Name":"A","AwayTeam.Name":"B"}""", 9);
        var game = new Game("CanContinue").Lists((Fixtures, [.. dated, .. undated]));

        var exception = await Assert.ThrowsAsync<GameUnavailableException>(() => Matches(game).GetFixturesAsync());

        Assert.Contains("9 of 12 fixtures without a date, so", exception.Message);
        Assert.Contains("Ask again", exception.Message);
    }

    [Fact]
    public async Task A_short_fixture_list_that_is_all_still_to_be_arranged_reads_with_a_warning()
    {
        var game = new Game("CanContinue").Lists((Fixtures, [
            """{"Competition.Name":"Liga","HomeTeam.Name":"A","AwayTeam.Name":"B"}""", """{"Competition.Name":"Liga","HomeTeam.Name":"B","AwayTeam.Name":"A"}""",
            """{"FixtureDate":"2028-07-01","Competition.Name":"Liga"}"""]));

        var fixtures = await Matches(game).GetFixturesAsync();

        Assert.Single(fixtures.Fixtures);
        Assert.Equal(0, game.ContinueReads);
        Assert.Contains("2 fixture(s) without a date (still to be arranged, or not sent yet)", Assert.Single(fixtures.Warnings));
    }

    [Fact]
    public async Task Some_undated_fixtures_of_a_season_sized_list_are_left_out_with_a_neutral_warning()
    {
        var dated = Enumerable.Range(10, 8).Select(day => $$$"""{"FixtureDate":"2028-07-{{{day}}}","Competition.Name":"Liga"}""");
        var game = new Game("CanContinue").Lists((Fixtures, [
            .. dated, """{"Competition.Name":"Cup","HomeTeam.Name":"A","AwayTeam.Name":"B"}""", """{"Competition.Name":"Cup","HomeTeam.Name":"B","AwayTeam.Name":"A"}"""]));

        var fixtures = await Matches(game).GetFixturesAsync();

        Assert.Equal(8, fixtures.Fixtures.Count);
        Assert.Equal("2 fixture(s) without a date (still to be arranged, or not sent yet) are not in the answer.", Assert.Single(fixtures.Warnings));
    }

    [Fact]
    public async Task Most_fixtures_of_a_team_season_without_a_date_while_the_game_is_idle_fail_too()
    {
        var undated = Enumerable.Repeat("""{"Competition.Name":"Liga","HomeTeam.Name":"A","AwayTeam.Name":"B"}""", 9);
        var game = new Game("CanContinue")
            .Lists((LeagueTeams, ["""{"UniqueId":1,"Name":"A"}"""]), ("[0].FixtureList", [.. undated, """{"FixtureDate":"2028-07-01","Competition.Name":"Liga"}"""]));

        var exception = await Assert.ThrowsAsync<GameUnavailableException>(() => Teams(game).GetSeasonAsync(1, []));

        Assert.Contains("9 of 10 fixtures of A without a date, so", exception.Message);
    }

    [Fact]
    public async Task A_fixture_whose_date_the_game_did_not_answer_is_an_anomaly_and_is_warned_about_when_left_out()
    {
        var pending = """{"values":{"Competition.Name":"Liga","HomeTeam.Name":"A","AwayTeam.Name":"B"},"pending":["FixtureDate"]}""";
        var game = new Game("CanContinue").Lists((Fixtures, [
            """{"FixtureDate":"2028-07-01","Competition.Name":"Liga"}""", """{"FixtureDate":"2028-07-08","Competition.Name":"Liga"}""",
            """{"FixtureDate":"2028-07-15","Competition.Name":"Liga"}""", """{"FixtureDate":"2028-07-22","Competition.Name":"Liga"}""", pending]));

        var fixtures = await Matches(game).GetFixturesAsync();

        Assert.Equal(4, fixtures.Fixtures.Count);
        Assert.Equal(1, game.ContinueReads);
        Assert.Contains("1 fixture(s) without a date", Assert.Single(fixtures.Warnings));
    }

    [Fact]
    public async Task Healthy_fixtures_never_ask_the_continue_state()
    {
        var game = new Game("Processing").Lists((Fixtures, ["""{"FixtureDate":"2028-07-11","Competition.Name":"Liga"}""", """{"Competition.Name":"Cup","HomeTeam.Name":"A"}"""]));

        var fixtures = await Matches(game).GetFixturesAsync();

        Assert.Single(fixtures.Fixtures);
        Assert.Equal(0, game.ContinueReads);
    }

    // A row with its place in the game's database, which a team's season names its players by.
    private static string Sourced(int index, string values) =>
        "{\"source\":{\"$ref\":\"Person\",\"index\":" + index + "},\"values\":" + values + "}";

    private static InboxBridgeClient Inbox(Game game)
    {
        var bridge = game.Bridge();
        return new InboxBridgeClient(bridge, new GameIds(bridge, new ResolvedIdsCache(), NullLogger<GameIds>.Instance, TimeProvider.System));
    }

    private static TeamsBridgeClient Teams(Game game, ILogger<GameBridge>? logger = null)
    {
        var bridge = game.Bridge(logger);
        return new TeamsBridgeClient(bridge, new GameVocabulary(bridge), new DatabaseSearchBridgeClient(bridge, new SearchedRecords()));
    }

    private static ScoutingBridgeClient Scouting(Game game)
    {
        var bridge = game.Bridge();
        return new ScoutingBridgeClient(
            bridge, new GameVocabulary(bridge), new RemovedFocusLog(), new SearchPositions(), NullLogger<ScoutingBridgeClient>.Instance);
    }

    private static DatabaseSearchBridgeClient Search(Game game) => new(game.Bridge(), new SearchedRecords());

    private static CompetitionsBridgeClient Competitions(Game game)
    {
        var bridge = game.Bridge();
        return new CompetitionsBridgeClient(bridge, new GameVocabulary(bridge), new CompetitionPlaces());
    }

    private static MatchesBridgeClient Matches(Game game)
    {
        var bridge = game.Bridge();
        return new MatchesBridgeClient(bridge, new GameVocabulary(bridge));
    }

    // The plugin: lists by a part of their path, records by a part of theirs, and the Continue button's state; anything
    // else answers as an empty list with a team name.
    private sealed class Game(string continueState)
    {
        private readonly List<(string Key, string Body)> _routes = [];
        private RouteHandler? _handler;

        public int ContinueReads => _handler?.Paths.Count(path => path.StartsWith("/get?root=continue")) ?? 0;

        public Game Lists(params (string Key, string[] Rows)[] lists)
        {
            foreach (var (key, rows) in lists)
            {
                var items = rows.Select(row => row.Contains("\"values\":") ? row : "{\"values\":" + row + "}");
                _routes.Insert(0, (key, "{\"count\":" + rows.Length + ",\"items\":[" + string.Join(',', items) + "]}"));
            }

            return this;
        }

        public Game Record(string key, string body)
        {
            _routes.Insert(0, (key, body));
            return this;
        }

        private readonly Dictionary<string, (string Reason, int Left)> _failures = [];
        private string? _failing;

        // The next `times` reads of a path holding this key answer 400 with this reason (the plugin's plain-text error).
        public Game FailWith400(string key, string reason, int times)
        {
            _failures[key] = (reason, times);
            return this;
        }

        public int ReadsOf(string key) => _handler?.Paths.Count(path => Uri.UnescapeDataString(path).Contains(key)) ?? 0;

        public GameBridge Bridge(ILogger<GameBridge>? logger = null)
        {
            _handler = new RouteHandler(path =>
            {
                var plain = Uri.UnescapeDataString(path);

                if (plain.StartsWith("/get?root=continue"))
                {
                    return "{\"values\":{\"State\":\"" + continueState + "\"}}";
                }

                if (plain.StartsWith("/write-check"))
                {
                    return """{"allowed":true,"date":"2028-07-11"}""";
                }

                if (plain.StartsWith("/set"))
                {
                    return """{"after":"john"}""";
                }

                if (plain.StartsWith("/enums"))
                {
                    // Every enum the vocabulary reads, with no values.
                    return "{" + string.Join(',', FootballManager.Infrastructure.Constants.TacticConstants.Enums
                        .Append(FootballManager.Infrastructure.Constants.GameConstants.StatusFlagsEnum).Select(name => "\"" + name + "\":{}")) + "}";
                }

                if (_failing is { } reason)
                {
                    _failing = null;
                    return reason;
                }

                return _routes.FirstOrDefault(route => plain.Contains(route.Key)).Body
                    ?? """{"values":{"TeamName":"Real Vilanova"},"count":0,"items":[]}""";
            }, path =>
            {
                var plain = Uri.UnescapeDataString(path);

                foreach (var (key, (reason, left)) in _failures)
                {
                    if (left > 0 && plain.Contains(key))
                    {
                        _failures[key] = (reason, left - 1);
                        _failing = reason;
                        return HttpStatusCode.BadRequest;
                    }
                }

                return HttpStatusCode.OK;
            });

            var factory = Substitute.For<IHttpClientFactory>();
            factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(_handler) { BaseAddress = new Uri("http://localhost:5121") });

            return new GameBridge(factory, logger ?? NullLogger<GameBridge>.Instance, new OwnTeamState());
        }
    }
}
