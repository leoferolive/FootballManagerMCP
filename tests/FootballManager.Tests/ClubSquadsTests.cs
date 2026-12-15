using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Application.Services;
using FootballManager.Domain.Players;
using FootballManager.Infrastructure.Clients;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FootballManager.Tests;

// get_club_teams and get_squad's squad: the club's other squads (reserves, youth teams), each a team of its own (issue 232).
public class ClubSquadsTests
{
    static ClubSquadsTests()
    {
        FootballManager.Infrastructure.Mappings.MapsterSetup.Ensure();
    }

    // The game as probed live (FM27 27.2.0, save Ituano): Club.Teams holds the first team, a Sub-20 with no players and a Sub-17.
    private static string Answer(string path)
    {
        var query = Uri.UnescapeDataString(path);

        if (query.StartsWith("/enums"))
        {
            return "{}";
        }

        if (query.Contains("list=Club.Teams&"))
        {
            return """
                {"count":3,"items":[
                  {"values":{"UniqueId":107216,"Name":"Ituano","Division.Name":"Serie B","PlayerCount":53},"pending":[]},
                  {"values":{"UniqueId":2000782003,"Name":"Ituano Sub-20","PlayerCount":0},"pending":["Division.Name"]},
                  {"values":{"UniqueId":2000782004,"Name":"Ituano Sub-17","PlayerCount":10},"pending":["Division.Name"]}]}
                """;
        }

        if (query.Contains("list=Club.Teams[0].Players&"))
        {
            return Items(("10", "Veteran"), ("11", "Prospect"));
        }

        if (query.Contains("list=Club.Teams[1].Players&"))
        {
            return Items();
        }

        if (query.Contains("list=Club.Teams[2].Players&"))
        {
            return Items(("11", "Prospect"), ("13", "Boy"));
        }

        // Whose team is current: the restore is verified against this, so a restore that wasn't sent would show.
        if (query.Contains("base=Club.Teams[2]&"))
        {
            return """{"values":{"UniqueId":2000782004}}""";
        }

        if (query.Contains("base=Club.Teams[1]&"))
        {
            return """{"values":{"UniqueId":2000782003}}""";
        }

        if (query.Contains("props=Team.UniqueId"))
        {
            return """{"values":{"Team.UniqueId":107216,"Club.MainTeam.UniqueId":107216}}""";
        }

        if (query.Contains("base=Club.MainTeam&"))
        {
            return """{"values":{"UniqueId":107216}}""";
        }

        if (query.Contains("base=Club.HighestLevelYouthTeam&"))
        {
            return """{"values":{"UniqueId":2000782003}}""";
        }

        if (query.Contains("base=Club.SecondHighestLevelYouthTeam&"))
        {
            return """{"values":{"UniqueId":2000782004}}""";
        }

        // A club without reserves: the game answers nothing.
        return """{"source":null,"values":{},"pending":["UniqueId"]}""";
    }

    private static string Items(params (string Id, string Name)[] players)
    {
        var rows = players.Select(p => "{\"values\":{\"UniqueId\":" + p.Id + ",\"Name\":\"" + p.Name + "\"}}");
        return "{\"count\":" + players.Length + ",\"items\":[" + string.Join(',', rows) + "]}";
    }

    private static (SquadBridgeClient Client, RouteHandler Game) Build(Func<string, System.Net.HttpStatusCode>? status = null, Func<string, string>? answer = null)
    {
        var game = new RouteHandler(answer ?? Answer, status);
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(game) { BaseAddress = new Uri("http://localhost:5121") });
        var bridge = new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState());
        return (new SquadBridgeClient(bridge, new GameVocabulary(bridge)), game);
    }

    [Fact]
    public async Task The_club_teams_are_the_items_of_the_clubs_team_list_with_keys_that_dont_depend_on_the_language()
    {
        var (client, _) = Build();

        var result = await client.GetClubTeamsAsync();

        Assert.Equal(["first", "youth1", "youth2"], result.Teams.Select(t => t.Key));
        Assert.Equal([107216, 2000782003, 2000782004], result.Teams.Select(t => t.Id));
        Assert.Equal([53, 0, 10], result.Teams.Select(t => t.PlayerCount));
        Assert.True(result.Teams[0].IsFirstTeam);
        Assert.False(result.Teams[1].IsFirstTeam);
        Assert.Equal("Serie B", result.Teams[0].League);
        Assert.Null(result.Teams[2].League);
        Assert.DoesNotContain(result.Warnings ?? [], w => w.Contains("reserves") || w.Contains("youth"));
    }

    // What get_squad does: the team list once, then the chosen team (no second lookup of the list).
    private static async Task<Squad> ReadAsync(SquadBridgeClient client, string key, bool includeStats = false)
    {
        var teams = (await client.GetClubTeamsAsync()).Teams;
        return await client.GetClubSquadAsync(teams.Single(t => t.Key == key), teams, [], false, includeStats, [], false, CancellationToken.None);
    }

    [Fact]
    public async Task League_and_count_left_unanswered_are_said_not_read_as_none()
    {
        var (client, _) = Build();

        var result = await client.GetClubTeamsAsync();

        var warning = Assert.Single(result.Warnings!);
        Assert.Contains("Ituano Sub-20", warning);
        Assert.Contains("Ituano Sub-17", warning);
        Assert.DoesNotContain("Serie B", warning);
    }

    [Fact]
    public async Task A_count_the_game_left_pending_is_counted_from_the_player_list_and_only_then()
    {
        var (client, game) = Build(answer: path => Uri.UnescapeDataString(path).Contains("list=Club.Teams&")
            ? """{"count":2,"items":[{"values":{"UniqueId":107216,"Name":"Ituano","PlayerCount":53}},{"values":{"UniqueId":2000782004,"Name":"Ituano Sub-17"},"pending":["PlayerCount"]}]}"""
            : Answer(path));

        var result = await client.GetClubTeamsAsync();

        Assert.Equal([53, 0], result.Teams.Select(t => t.PlayerCount));
        var lists = game.Paths.Select(Uri.UnescapeDataString).Where(p => p.Contains(".Players&")).ToList();
        Assert.Equal("Club.Teams[1].Players", Assert.Single(lists).Split("list=")[1].Split('&')[0]);
    }

    [Fact]
    public async Task A_key_whose_team_is_there_but_its_id_stays_unanswered_is_named_not_treated_as_absent()
    {
        var (client, game) = Build(answer: path => Uri.UnescapeDataString(path).Contains("base=Club.SecondHighestLevelYouthTeam&")
            ? """{"source":{"$ref":"Team","index":5},"values":{},"pending":["UniqueId"]}"""
            : Answer(path));

        var result = await client.GetClubTeamsAsync();

        Assert.Contains(result.Warnings!, w => w.Contains("'youth2'") && w.Contains("unanswered"));
        Assert.Equal(["youth2"], result.UnresolvedKeys);
        Assert.Equal("team2000782004", result.Teams[2].Key);
        Assert.Equal(2, game.Paths.Select(Uri.UnescapeDataString).Count(p => p.Contains("base=Club.SecondHighestLevelYouthTeam&")));
    }

    [Fact]
    public async Task A_key_whose_team_couldnt_be_looked_up_is_a_game_error_not_a_missing_squad()
    {
        var (service, game) = Service();
        game.GetClubTeamsAsync(default).ReturnsForAnyArgs(new ClubTeams
        {
            Teams = [new ClubTeam { Id = 100, Key = "first", Name = "Club A", IsFirstTeam = true }, new ClubTeam { Id = 300, Key = "team300", Name = "Club A Sub-20" }],
            UnresolvedKeys = ["youth1"]
        });

        var result = await service.GetSquadAsync(squad: "youth1");

        Assert.IsType<GameUnavailableError>(Assert.Single(result.Errors));
    }

    [Fact]
    public async Task Another_squads_player_ids_left_unanswered_are_read_again_then_said()
    {
        var (client, game) = Build(answer: path => Uri.UnescapeDataString(path).Contains("list=Club.Teams[0].Players&props=UniqueId")
            ? """{"count":2,"items":[{"values":{"UniqueId":10}},{"values":{},"pending":["UniqueId"]}]}"""
            : Answer(path));

        var squad = await ReadAsync(client, "youth2");

        Assert.Contains(squad.Warnings!, w => w.Contains("alsoInSquads") && w.Contains("Ituano"));
        Assert.Equal(2, game.Paths.Select(Uri.UnescapeDataString).Count(p => p.Contains("list=Club.Teams[0].Players&props=UniqueId")));
    }

    [Fact]
    public async Task A_key_that_could_not_be_looked_up_is_named_in_the_warnings()
    {
        var (client, _) = Build(status: path => Uri.UnescapeDataString(path).Contains("base=Club.SecondHighestLevelYouthTeam&")
            ? System.Net.HttpStatusCode.InternalServerError : System.Net.HttpStatusCode.OK);

        var result = await client.GetClubTeamsAsync();

        Assert.Contains(result.Warnings!, w => w.Contains("'youth2'"));
        Assert.Equal("team2000782004", result.Teams[2].Key);
    }

    [Fact]
    public async Task A_squad_whose_id_or_name_stays_unanswered_is_read_again_then_said_not_dropped()
    {
        var (client, game) = Build(answer: path => Uri.UnescapeDataString(path).Contains("list=Club.Teams&")
            ? """{"count":2,"items":[{"values":{"UniqueId":107216,"Name":"Ituano","PlayerCount":53}},{"values":{"UniqueId":2000782004,"PlayerCount":10},"pending":["Name"]}]}"""
            : Answer(path));

        var result = await client.GetClubTeamsAsync();

        Assert.Equal(1, result.Unread);
        Assert.Single(result.Teams);
        Assert.Contains(result.Warnings!, w => w.Contains("not the whole club"));
        Assert.Equal(2, game.Paths.Select(Uri.UnescapeDataString).Count(p => p.Contains("list=Club.Teams&")));
    }

    [Fact]
    public async Task A_squad_answered_on_the_second_read_is_listed_without_a_warning_for_it()
    {
        var reads = 0;
        var (client, _) = Build(answer: path => Uri.UnescapeDataString(path).Contains("list=Club.Teams&") && reads++ == 0
            ? """{"count":2,"items":[{"values":{"UniqueId":107216,"Name":"Ituano","PlayerCount":53}},{"values":{"UniqueId":2000782003},"pending":["Name"]}]}"""
            : Answer(path));

        var result = await client.GetClubTeamsAsync();

        Assert.Equal(0, result.Unread);
        Assert.Equal(3, result.Teams.Count);
        Assert.DoesNotContain(result.Warnings ?? [], w => w.Contains("whole club"));
    }

    [Theory]
    [InlineData("u17")]
    [InlineData("sub")]
    public async Task With_squads_left_unread_a_squad_not_surely_matched_is_a_game_error_not_a_missing_squad(string selector)
    {
        var (service, game) = Service();
        game.GetClubTeamsAsync(default).ReturnsForAnyArgs(new ClubTeams
        {
            Teams =
            [
                new ClubTeam { Id = 100, Key = "first", Name = "Club A", IsFirstTeam = true },
                new ClubTeam { Id = 300, Key = "youth1", Name = "Club A Sub-20" }
            ],
            Unread = 1
        });

        var result = await service.GetSquadAsync(squad: selector);

        Assert.IsType<GameUnavailableError>(Assert.Single(result.Errors));
        await game.DidNotReceiveWithAnyArgs().GetClubSquadAsync(default!, default!, default!, default, default, default!, default, default);
    }

    [Fact]
    public async Task A_players_injury_or_statuses_left_unanswered_make_his_availability_unknown()
    {
        var (client, _) = Build(answer: path => Uri.UnescapeDataString(path).Contains("list=Club.Teams[2].Players&") && !Uri.UnescapeDataString(path).Contains("props=UniqueId&")
            ? """{"count":2,"items":[{"values":{"UniqueId":11,"Name":"Prospect"},"pending":["IsInjured"]},{"values":{"UniqueId":13,"Name":"Boy"}}]}"""
            : Answer(path));

        var squad = await ReadAsync(client, "youth2");

        Assert.True(squad.Players.Single(p => p.Id == 11).StatusesUnread);
        Assert.False(squad.Players.Single(p => p.Id == 13).StatusesUnread);
        Assert.Contains(squad.Warnings!, w => w.Contains("Prospect (IsInjured)"));
    }

    [Fact]
    public async Task Hidden_values_left_unanswered_are_said_and_not_read_as_masked()
    {
        var (client, _) = Build(answer: path => Uri.UnescapeDataString(path).Contains("list=Club.Teams[2].Players&") && !Uri.UnescapeDataString(path).Contains("props=UniqueId&")
            ? """{"count":1,"items":[{"values":{"UniqueId":11,"Name":"Prospect"},"pending":["PlayerCurrentAbility","PlayerPotentialAbility"]}]}"""
            : Answer(path));
        var teams = (await client.GetClubTeamsAsync()).Teams;

        var squad = await client.GetClubSquadAsync(teams.Single(t => t.Key == "youth2"), teams, [], true, false, [], false, CancellationToken.None);

        Assert.True(squad.HiddenUnread);
        Assert.Contains(squad.Warnings!, w => w.Contains("PlayerCurrentAbility") && w.Contains("unknown"));
    }

    [Fact]
    public async Task Hidden_values_the_game_didnt_answer_are_not_called_masked()
    {
        var (service, game) = Service();
        game.GetClubSquadAsync(default!, default!, default!, default, default, default!, default, default)
            .ReturnsForAnyArgs(_ => new Squad { TeamName = "x", Players = [new Player { Id = 1, Name = "A" }], HiddenUnread = true });

        var result = await service.GetSquadAsync(includeHidden: true, squad: "youth1");

        Assert.True(result.IsSuccess);
        Assert.False(result.Value.HiddenDataMasked);
    }

    [Fact]
    public async Task A_player_whose_id_stays_unanswered_is_left_out_and_said_not_given_an_invented_id()
    {
        var (client, _) = Build(answer: path => Uri.UnescapeDataString(path).Contains("list=Club.Teams[2].Players&") && !Uri.UnescapeDataString(path).Contains("props=UniqueId&")
            ? """{"count":2,"items":[{"values":{"Name":"Nameless"},"pending":["UniqueId"]},{"values":{"UniqueId":13,"Name":"Boy"}}]}"""
            : Answer(path));

        var squad = await ReadAsync(client, "youth2");

        Assert.Equal([13], squad.Players.Select(p => p.Id));
        Assert.Contains(squad.Warnings!, w => w.Contains("Nameless") && w.Contains("UniqueId"));
    }

    [Fact]
    public async Task With_squads_left_unread_a_key_still_picks_its_squad()
    {
        var (service, game) = Service();
        game.GetClubTeamsAsync(default).ReturnsForAnyArgs(new ClubTeams
        {
            Teams =
            [
                new ClubTeam { Id = 100, Key = "first", Name = "Club A", IsFirstTeam = true },
                new ClubTeam { Id = 300, Key = "youth1", Name = "Club A Sub-20" }
            ],
            Unread = 1
        });

        var result = await service.GetSquadAsync(squad: "youth1");

        Assert.True(result.IsSuccess);
        Assert.Equal(300, result.Value.TeamId);
        Assert.Contains(result.Value.Warnings!, w => w.Contains("alsoInSquads can't name them"));
    }

    [Fact]
    public async Task A_club_without_reserves_has_no_warning_for_it()
    {
        var (client, _) = Build();

        var result = await client.GetClubTeamsAsync();

        Assert.DoesNotContain(result.Warnings!, w => w.Contains("reserves"));
    }

    [Fact]
    public async Task Stats_the_game_left_pending_for_another_squad_are_said()
    {
        var stat = FootballManager.Infrastructure.Constants.GameConstants.PlayerSeasonStats[0];
        var (client, _) = Build(answer: path => Uri.UnescapeDataString(path).Contains("list=Club.Teams[2].Players&") && Uri.UnescapeDataString(path).Contains("ref=team:")
            ? "{\"count\":1,\"items\":[{\"values\":{\"UniqueId\":13,\"Name\":\"Boy\"},\"pending\":[\"" + stat + "\"]}]}"
            : Answer(path));

        var squad = await ReadAsync(client, "youth2", includeStats: true);

        Assert.Contains(squad.Warnings!, w => w.Contains(stat) && w.Contains("unknown, not zero"));
    }

    [Fact]
    public async Task A_failed_read_of_another_squad_still_puts_the_users_team_back()
    {
        var (client, game) = Build(status: path => Uri.UnescapeDataString(path).Contains("ref=team:Club.Teams[2]")
            ? System.Net.HttpStatusCode.InternalServerError : System.Net.HttpStatusCode.OK);

        await Assert.ThrowsAnyAsync<Exception>(() => ReadAsync(client, "youth2"));

        Assert.Contains(game.Paths.Select(Uri.UnescapeDataString), p => p.Contains("ref=team:Club.MainTeam"));
    }

    [Fact]
    public async Task Another_squad_is_read_with_its_team_as_context_and_the_users_team_is_put_back()
    {
        var (client, game) = Build();

        var squad = await ReadAsync(client, "youth2");

        var paths = game.Paths.Select(Uri.UnescapeDataString).ToList();
        var read = paths.Single(p => p.Contains("list=Club.Teams[2].Players&") && p.Contains("ref=team:Club.Teams[2]"));
        Assert.Equal("Ituano Sub-17", squad.TeamName);
        Assert.Equal([11, 13], squad.Players.Select(p => p.Id));

        // The club's main team goes back as the "team" context after the read.
        Assert.True(paths.FindIndex(p => p.Contains("ref=team:Club.MainTeam")) > paths.IndexOf(read));
    }

    [Fact]
    public async Task A_player_in_more_than_one_squad_says_which_others()
    {
        var (client, _) = Build();

        var squad = await ReadAsync(client, "youth2");

        Assert.Equal(["first"], squad.Players.Single(p => p.Id == 11).AlsoInSquads);
        Assert.Null(squad.Players.Single(p => p.Id == 13).AlsoInSquads);
    }

    [Fact]
    public async Task A_squad_with_no_players_is_an_empty_answer_with_a_note_not_an_error()
    {
        var (client, _) = Build();

        var squad = await ReadAsync(client, "youth1");

        Assert.Empty(squad.Players);
        Assert.Contains(squad.Warnings!, w => w.Contains("no players"));
    }

    private static (SquadService Service, ISquadGameClient Game) Service()
    {
        var game = Substitute.For<ISquadGameClient>();
        game.GetClubTeamsAsync(default).ReturnsForAnyArgs(new ClubTeams
        {
            Teams =
            [
                new ClubTeam { Id = 100, Key = "first", Name = "Club A", IsFirstTeam = true },
                new ClubTeam { Id = 300, Key = "youth1", Name = "Club A Sub-20" }
            ]
        });
        game.GetSquadAsync(default!, default, default, default!, default, default).ReturnsForAnyArgs(call => new Squad { TeamName = "x" });
        game.GetClubSquadAsync(default!, default!, default!, default, default, default!, default, default).ReturnsForAnyArgs(call => new Squad { TeamName = "x" });
        return (new SquadService(game), game);
    }

    [Theory]
    [InlineData("youth1")]
    [InlineData("YOUTH1")]
    [InlineData("300")]
    [InlineData("Club A Sub-20")]
    public async Task A_squad_is_chosen_by_key_id_or_name(string selector)
    {
        var (service, game) = Service();

        var result = await service.GetSquadAsync(squad: selector);

        Assert.True(result.IsSuccess);
        Assert.Equal(300, result.Value.TeamId);
        Assert.Equal("youth1", result.Value.SquadKey);
        Assert.Contains(result.Value.Warnings!, w => w.Contains("whole club"));
        await game.Received().GetClubSquadAsync(
            Arg.Is<ClubTeam>(t => t.Key == "youth1"), Arg.Any<IReadOnlyCollection<ClubTeam>>(), Arg.Any<IReadOnlyCollection<AttributeDefinition>>(),
            Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<IReadOnlyCollection<PlayerStatGroup>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
        Assert.Contains(result.Value.Warnings!, w => w.Contains("nextMatch"));
    }

    [Theory]
    [InlineData("sub-20", 300)]
    [InlineData("Sub 20", 300)]
    [InlineData("SUB-17", 301)]
    [InlineData("club a sub-17", 301)]
    [InlineData("Club A", 100)]
    public async Task A_squad_is_chosen_by_an_unambiguous_part_of_its_name_or_the_exact_whole_name(string selector, int id)
    {
        var (service, _) = ThreeTeams();

        var result = await service.GetSquadAsync(squad: selector);

        Assert.True(result.IsSuccess);
        Assert.Equal(id, result.Value.TeamId ?? 100);
    }

    [Fact]
    public async Task A_part_of_a_name_shared_by_several_squads_lists_the_candidates()
    {
        var (service, _) = ThreeTeams();

        var result = await service.GetSquadAsync(squad: "sub");

        var error = Assert.IsType<ValidationError>(Assert.Single(result.Errors));
        Assert.Contains("matches more than one squad", error.ErrorMessages.Single());
        Assert.Contains("(id 300)", error.ErrorMessages.Single());
        Assert.Contains("(id 301)", error.ErrorMessages.Single());
    }

    [Fact]
    public async Task A_team_that_moved_in_the_list_is_not_read_as_another()
    {
        var (client, _) = Build(answer: path => Uri.UnescapeDataString(path).Contains("base=Club.Teams[2]&") ? """{"values":{"UniqueId":999}}""" : Answer(path));

        await Assert.ThrowsAsync<GameUnavailableException>(() => ReadAsync(client, "youth2"));
    }

    private static (SquadService Service, ISquadGameClient Game) ThreeTeams()
    {
        var (service, game) = Service();
        game.GetClubTeamsAsync(default).ReturnsForAnyArgs(new ClubTeams
        {
            Teams =
            [
                new ClubTeam { Id = 100, Key = "first", Name = "Club A", IsFirstTeam = true },
                new ClubTeam { Id = 300, Key = "youth1", Name = "Club A Sub-20" },
                new ClubTeam { Id = 301, Key = "youth2", Name = "Club A Sub-17" }
            ]
        });
        return (service, game);
    }

    [Fact]
    public async Task The_first_team_chosen_by_key_is_the_default_read()
    {
        var (service, game) = Service();

        var result = await service.GetSquadAsync(squad: "first");

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value.TeamId);
        await game.ReceivedWithAnyArgs(1).GetSquadAsync(default!, default, default, default!, default, default);
        await game.DidNotReceiveWithAnyArgs().GetClubSquadAsync(default!, default!, default!, default, default, default!, default, default);
    }

    [Fact]
    public async Task A_squad_the_club_doesnt_have_is_an_error_that_lists_the_ones_it_has()
    {
        var (service, game) = Service();

        var result = await service.GetSquadAsync(squad: "u17");

        var error = Assert.IsType<ValidationError>(Assert.Single(result.Errors));
        Assert.Contains("youth1 = Club A Sub-20 (id 300)", error.ErrorMessages.Single());
        Assert.Contains("first = Club A (id 100)", error.ErrorMessages.Single());
        await game.DidNotReceiveWithAnyArgs().GetSquadAsync(default!, default, default, default!, default, default);
        await game.DidNotReceiveWithAnyArgs().GetClubSquadAsync(default!, default!, default!, default, default, default!, default, default);
    }

    [Fact]
    public async Task The_first_team_only_options_are_refused_for_another_squad()
    {
        var (service, _) = Service();

        var result = await service.GetSquadAsync(includeDiscipline: true, squad: "youth1");

        Assert.IsType<ValidationError>(Assert.Single(result.Errors));
    }

    [Fact]
    public async Task The_game_being_unavailable_is_an_error_not_an_exception()
    {
        var (service, game) = Service();
        game.GetClubTeamsAsync(default).ReturnsForAnyArgs<Task<ClubTeams>>(_ => throw new GameUnavailableException("no game"));

        var result = await service.GetClubTeamsAsync();

        Assert.IsType<GameUnavailableError>(Assert.Single(result.Errors));
    }

    [Fact]
    public async Task Without_squad_the_club_teams_are_not_looked_up()
    {
        var (service, game) = Service();

        var result = await service.GetSquadAsync();

        Assert.True(result.IsSuccess);
        await game.DidNotReceiveWithAnyArgs().GetClubTeamsAsync(default);
        await game.DidNotReceiveWithAnyArgs().GetClubSquadAsync(default!, default!, default!, default, default, default!, default, default);
    }
}
