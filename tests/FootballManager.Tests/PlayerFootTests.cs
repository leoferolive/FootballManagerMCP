using System.Text.Json;
using FootballManager.Api.Responses.Players;
using FootballManager.Domain.Players;
using FootballManager.Domain.Scouting;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos.Players;
using FootballManager.Infrastructure.Dtos.Scouting;
using FootballManager.Infrastructure.Mappings;
using Mapster;

namespace FootballManager.Tests;

// A player's footedness lives in a record of its own and only answers with the full path. The values are read from an
// FM27 27.1.1 save in Portuguese (Portugal): one player for each of the game's five preferred feet.
public class PlayerFootTests
{
    private readonly TypeAdapterConfig _config = new();

    public PlayerFootTests()
    {
        new MappingConfig().Register(_config);
        new Api.Mappings.MappingConfig().Register(_config);
    }

    [Theory]
    [InlineData(0, "Só Esquerdo", 20, 7, PreferredFoot.LeftOnly)]
    [InlineData(1, "Esquerdo", 20, 10, PreferredFoot.Left)]
    [InlineData(2, "Só Direito", 5, 20, PreferredFoot.RightOnly)]
    [InlineData(3, "Direito", 8, 20, PreferredFoot.Right)]
    [InlineData(4, "Qualquer", 18, 20, PreferredFoot.Either)]
    public void A_squad_players_preferred_foot_reads_as_a_name_beside_the_games_label(
        int value, string label, int left, int right, PreferredFoot expected)
    {
        var json = $$"""
            {"UniqueId":1,"Name":"Fixture","Footedness.PreferredFoot":{{value}},"Footedness.PreferredFootShortString":"{{label}}",
             "Footedness.LeftFootedness":{{left}},"Footedness.RightFootedness":{{right}}}
            """;

        var player = JsonSerializer.Deserialize<BridgePlayerDto>(json)!.Adapt<Player>(_config);

        Assert.Equal(expected, player.Foot!.Preferred);
        Assert.Equal(label, player.Foot.Label);
        Assert.Equal(left, player.Foot.Left);
        Assert.Equal(right, player.Foot.Right);

        var response = player.Adapt<PlayerResponse>(_config);
        Assert.Equal(expected, response.Foot!.Preferred);
        Assert.Equal(label, response.Foot.Label);
        Assert.Equal(left, response.Foot.Left);
        Assert.Equal(right, response.Foot.Right);
    }

    [Fact]
    public void A_scouted_players_foot_reads_the_same_way()
    {
        var json = $$"""
            {"UniqueId":2,"Name":"Fixture","{{GameConstants.PreferredFoot}}":4,"{{GameConstants.PreferredFootLabel}}":"Qualquer",
             "{{GameConstants.LeftFoot}}":18,"{{GameConstants.RightFoot}}":20}
            """;

        var player = JsonSerializer.Deserialize<BridgeScoutedPlayerDto>(json)!.Adapt<ScoutedPlayer>(_config);

        Assert.Equal(PreferredFoot.Either, player.Foot!.Preferred);
        Assert.Equal(18, player.Foot.Left);
        Assert.Equal(20, player.Foot.Right);

        var response = player.Adapt<Api.Responses.Scouting.ScoutedPlayerResponse>(_config);
        Assert.Equal(PreferredFoot.Either, response.Foot!.Preferred);
    }

    [Fact]
    public void A_foot_strength_the_game_masks_is_left_out_rather_than_read_as_a_weak_foot()
    {
        var player = new BridgePlayerDto { Id = 1, Name = "Fixture", PreferredFoot = 1, PreferredFootLabel = "Esquerdo", LeftFoot = 20, RightFoot = 0 }
            .Adapt<Player>(_config);

        Assert.Equal(20, player.Foot!.Left);
        Assert.Null(player.Foot.Right);

        var absent = new BridgePlayerDto { Id = 1, Name = "Fixture", PreferredFoot = 1 }.Adapt<Player>(_config);

        Assert.Null(absent.Foot!.Left);
        Assert.Null(absent.Foot.Label);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(5)]
    [InlineData(-1)]
    public void A_player_read_without_a_valid_preferred_foot_keeps_the_strengths_only(int? value)
    {
        var player = new BridgePlayerDto { Id = 1, Name = "Fixture", PreferredFoot = value, LeftFoot = 20, RightFoot = 8 }.Adapt<Player>(_config);

        Assert.Null(player.Foot!.Preferred);
        Assert.Equal(20, player.Foot.Left);
        Assert.Null(player.Adapt<PlayerResponse>(_config).Foot!.Preferred);
    }

    [Theory]
    [InlineData(1, 8, 20)]
    [InlineData(0, 5, 20)]
    [InlineData(3, 20, 8)]
    [InlineData(2, 20, 5)]
    public void A_preferred_foot_the_strengths_contradict_is_left_out_but_the_rest_stays(int value, int left, int right)
    {
        var player = new BridgePlayerDto { Id = 1, Name = "Fixture", PreferredFoot = value, PreferredFootLabel = "Esquerdo", LeftFoot = left, RightFoot = right }
            .Adapt<Player>(_config);

        Assert.Null(player.Foot!.Preferred);
        Assert.Equal("Esquerdo", player.Foot.Label);
        Assert.Equal(left, player.Foot.Left);
        Assert.Equal(right, player.Foot.Right);
    }

    [Fact]
    public void A_masked_label_and_strengths_leave_only_the_preferred_foot()
    {
        var player = new BridgePlayerDto { Id = 1, Name = "Fixture", PreferredFoot = 3, PreferredFootLabel = "-", LeftFoot = 0, RightFoot = 0 }
            .Adapt<Player>(_config);

        Assert.Equal(PreferredFoot.Right, player.Foot!.Preferred);
        Assert.Null(player.Foot.Label);
        Assert.Null(player.Foot.Left);
        Assert.Null(player.Foot.Right);
    }

    [Fact]
    public void Nothing_known_of_the_foot_leaves_it_out()
    {
        var player = new BridgePlayerDto { Id = 1, Name = "Fixture", PreferredFootLabel = "-", LeftFoot = 0, RightFoot = 0 }.Adapt<Player>(_config);

        Assert.Null(player.Foot);
    }
}
