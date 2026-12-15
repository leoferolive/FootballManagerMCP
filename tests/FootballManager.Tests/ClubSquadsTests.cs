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

    private static string Answer(string path)
    {
        var query = Uri.UnescapeDataString(path);

        if (query.StartsWith("/enums"))
        {
            return "{}";
        }

        // The ids of a team's players (get_club_teams, and who is in more than one squad).
        if (query.Contains("list=Club.MainTeam.Players&"))
        {
            return Items(("10", "Veteran"), ("11", "Prospect"));
        }

        if (query.Contains("list=Club.ReservesTeam.Players&"))
        {
            return Items(("11", "Prospect"), ("12", "Reserve Kid"));
        }

        if (query.Contains("list=Club.YouthTeam.Players&"))
        {
            return Items(("13", "Boy"));
        }

        if (query.Contains("base=Club.MainTeam&"))
        {
            return """{"values":{"UniqueId":100,"Name":"Club A","Division.Name":"Serie B"}}""";
        }

        if (query.Contains("base=Club.ReservesTeam&"))
        {
            return """{"values":{"UniqueId":200,"Name":"Club A B","Division.Name":""}}""";
        }

        if (query.Contains("base=Club.YouthTeam&"))
        {
            return """{"values":{"UniqueId":300,"Name":"Club A Sub-20","Division.Name":"Sub-20"}}""";
        }

        // The slots this club doesn't have: the game answers no value.
        return """{"values":{},"errors":{"UniqueId":"no such property"}}""";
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
    public async Task The_club_teams_are_the_slots_the_game_answers_for_with_their_ids_names_and_player_counts()
    {
        var (client, _) = Build();

        var result = await client.GetClubTeamsAsync();

        Assert.Equal(["first", "reserves", "youth"], result.Teams.Select(t => t.Key));
        Assert.Equal([100, 200, 300], result.Teams.Select(t => t.Id));
        Assert.Equal([2, 2, 1], result.Teams.Select(t => t.PlayerCount));
        Assert.True(result.Teams[0].IsFirstTeam);
        Assert.False(result.Teams[1].IsFirstTeam);
        Assert.Equal("Club A Sub-20", result.Teams[2].Name);
        Assert.Null(result.Teams[1].League);
        Assert.Equal("Sub-20", result.Teams[2].League);

        // The slots the club doesn't have are said, not hidden.
        Assert.Equal(3, result.Warnings!.Count);
        Assert.Contains(result.Warnings, w => w.Contains("youth3"));
    }

    [Fact]
    public async Task Another_squad_is_read_with_its_team_as_context_and_the_users_team_is_put_back()
    {
        var (client, game) = Build();

        var squad = await client.GetSquadAsync([], false, false, [], false, CancellationToken.None, "reserves");

        var read = game.Paths.Select(Uri.UnescapeDataString).Single(p => p.Contains("list=Club.ReservesTeam.Players&") && p.Contains("ref=team:Club.ReservesTeam"));
        Assert.Equal("Club A B", squad.TeamName);
        Assert.Equal([11, 12], squad.Players.Select(p => p.Id));

        // The restore: the club's main team goes back as the "team" context after the read.
        var restore = game.Paths.Select(Uri.UnescapeDataString).Select((p, i) => (p, i)).Single(x => x.p.Contains("ref=team:Club.MainTeam"));
        var readAt = game.Paths.Select(Uri.UnescapeDataString).ToList().IndexOf(read);
        Assert.True(restore.i > readAt);
    }

    [Fact]
    public async Task A_player_in_more_than_one_squad_says_which_others()
    {
        var (client, _) = Build();

        var squad = await client.GetSquadAsync([], false, false, [], false, CancellationToken.None, "reserves");

        Assert.Equal(["first"], squad.Players.Single(p => p.Id == 11).AlsoInSquads);
        Assert.Null(squad.Players.Single(p => p.Id == 12).AlsoInSquads);
    }

    private static (SquadService Service, ISquadGameClient Game) Service()
    {
        var game = Substitute.For<ISquadGameClient>();
        game.GetClubTeamsAsync(default).ReturnsForAnyArgs(new ClubTeams
        {
            Teams =
            [
                new ClubTeam { Id = 100, Key = "first", Name = "Club A", IsFirstTeam = true },
                new ClubTeam { Id = 300, Key = "youth", Name = "Club A Sub-20" }
            ]
        });
        game.GetSquadAsync(default!, default, default, default!, default, default, default).ReturnsForAnyArgs(call => new Squad { TeamName = "x" });
        return (new SquadService(game), game);
    }

    [Theory]
    [InlineData("youth")]
    [InlineData("YOUTH")]
    [InlineData("300")]
    [InlineData("Club A Sub-20")]
    public async Task A_squad_is_chosen_by_key_id_or_name(string selector)
    {
        var (service, game) = Service();

        var result = await service.GetSquadAsync(teamSelector: selector);

        Assert.True(result.IsSuccess);
        Assert.Equal(300, result.Value.TeamId);
        Assert.Equal("youth", result.Value.SquadKey);
        Assert.Contains(result.Value.Warnings!, w => w.Contains("whole club"));
        await game.Received().GetSquadAsync(Arg.Any<IReadOnlyCollection<AttributeDefinition>>(), Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<IReadOnlyCollection<PlayerStatGroup>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>(), "youth");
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
        Assert.Contains("youth = Club A Sub-20 (id 300)", error.ErrorMessages.Single());
        Assert.Contains("first = Club A (id 100)", error.ErrorMessages.Single());
        await game.DidNotReceiveWithAnyArgs().GetSquadAsync(default!, default, default, default!, default, default, default);
    }

    [Fact]
    public async Task The_first_team_only_options_are_refused_for_another_squad()
    {
        var (service, _) = Service();

        var result = await service.GetSquadAsync(includeDiscipline: true, teamSelector: "youth");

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
