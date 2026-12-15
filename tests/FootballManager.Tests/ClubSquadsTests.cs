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

    private static (SquadBridgeClient Client, RouteHandler Game) Build()
    {
        var game = new RouteHandler(Answer);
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
        Assert.Null(result.Warnings);
    }

    [Fact]
    public async Task Another_squad_is_read_with_its_team_as_context_and_the_users_team_is_put_back()
    {
        var (client, game) = Build();

        var squad = await client.GetSquadAsync([], false, false, [], false, CancellationToken.None, "youth2");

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

        var squad = await client.GetSquadAsync([], false, false, [], false, CancellationToken.None, "youth2");

        Assert.Equal(["first"], squad.Players.Single(p => p.Id == 11).AlsoInSquads);
        Assert.Null(squad.Players.Single(p => p.Id == 13).AlsoInSquads);
    }

    [Fact]
    public async Task A_squad_with_no_players_is_an_empty_answer_with_a_note_not_an_error()
    {
        var (client, _) = Build();

        var squad = await client.GetSquadAsync([], false, false, [], false, CancellationToken.None, "youth1");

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
        game.GetSquadAsync(default!, default, default, default!, default, default, default).ReturnsForAnyArgs(call => new Squad { TeamName = "x" });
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

        var result = await service.GetSquadAsync(teamSelector: selector);

        Assert.True(result.IsSuccess);
        Assert.Equal(300, result.Value.TeamId);
        Assert.Equal("youth1", result.Value.SquadKey);
        Assert.Contains(result.Value.Warnings!, w => w.Contains("whole club"));
        await game.Received().GetSquadAsync(Arg.Any<IReadOnlyCollection<AttributeDefinition>>(), Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<IReadOnlyCollection<PlayerStatGroup>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>(), "youth1");
    }

    [Fact]
    public async Task The_first_team_chosen_by_key_is_the_default_read()
    {
        var (service, game) = Service();

        var result = await service.GetSquadAsync(teamSelector: "first");

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value.TeamId);
        await game.Received().GetSquadAsync(Arg.Any<IReadOnlyCollection<AttributeDefinition>>(), Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<IReadOnlyCollection<PlayerStatGroup>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>(), null);
    }

    [Fact]
    public async Task A_squad_the_club_doesnt_have_is_an_error_that_lists_the_ones_it_has()
    {
        var (service, game) = Service();

        var result = await service.GetSquadAsync(teamSelector: "u17");

        var error = Assert.IsType<ValidationError>(Assert.Single(result.Errors));
        Assert.Contains("youth1 = Club A Sub-20 (id 300)", error.ErrorMessages.Single());
        Assert.Contains("first = Club A (id 100)", error.ErrorMessages.Single());
        await game.DidNotReceiveWithAnyArgs().GetSquadAsync(default!, default, default, default!, default, default, default);
    }

    [Fact]
    public async Task The_first_team_only_options_are_refused_for_another_squad()
    {
        var (service, _) = Service();

        var result = await service.GetSquadAsync(includeDiscipline: true, teamSelector: "youth1");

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
}
