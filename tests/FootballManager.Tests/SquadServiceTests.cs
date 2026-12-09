using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Application.Services;
using FootballManager.Domain.Database;
using FootballManager.Domain.Matches;
using FootballManager.Domain.Messages;
using FootballManager.Domain.Players;
using FootballManager.Domain.Tactics;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace FootballManager.Tests;

public class SquadServiceTests
{
    private readonly ISquadGameClient _game = Substitute.For<ISquadGameClient>();
    private readonly SquadService _service;

    public SquadServiceTests()
    {
        _service = new SquadService(_game);
    }

    private void Returns(params Player[] players)
    {
        _game.GetSquadAsync(default!, default, default, default!, default)
            .ReturnsForAnyArgs(_ => new Squad { TeamName = "Real Vilanova", Players = [.. players] });
    }

    private static Player Plain() => new() { Id = 1, Name = "A" };

    private static Player WithAbility() => new() { Id = 2, Name = "B", CurrentAbility = 120 };

    [Fact]
    public async Task Without_attributes_none_are_asked_for()
    {
        Returns(Plain());

        await _service.GetSquadAsync();

        await _game.Received(1).GetSquadAsync(
            Arg.Is<IReadOnlyCollection<AttributeDefinition>>(a => a.Count == 0), false, false, Arg.Is<IReadOnlyCollection<PlayerStatGroup>>(g => g.Count == 0), false, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Visible_attributes_never_include_the_hidden_ones()
    {
        Returns(Plain());

        await _service.GetSquadAsync(includeAttributes: true, includeStats: true);

        await _game.Received(1).GetSquadAsync(
            Arg.Is<IReadOnlyCollection<AttributeDefinition>>(a => a.Count == PlayerAttributes.Visible.Count && a.All(d => !d.IsHidden)),
            false, true, Arg.Any<IReadOnlyCollection<PlayerStatGroup>>(), false, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Hidden_values_are_asked_for_only_when_requested()
    {
        Returns(WithAbility());

        await _service.GetSquadAsync(includeHidden: true);

        await _game.Received(1).GetSquadAsync(
            Arg.Is<IReadOnlyCollection<AttributeDefinition>>(a => a.Count == PlayerAttributes.Hidden.Count && a.All(d => d.IsHidden)),
            true, false, Arg.Any<IReadOnlyCollection<PlayerStatGroup>>(), false, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Hidden_values_the_game_masked_are_flagged()
    {
        Returns(Plain());

        Assert.True((await _service.GetSquadAsync(includeHidden: true)).Value.HiddenDataMasked);
    }

    [Fact]
    public async Task Hidden_values_the_game_showed_are_not_flagged()
    {
        Returns(Plain(), WithAbility());

        Assert.False((await _service.GetSquadAsync(includeHidden: true)).Value.HiddenDataMasked);
    }

    [Fact]
    public async Task The_mask_flag_stays_off_when_hidden_values_were_not_asked_for()
    {
        Returns(Plain());

        Assert.False((await _service.GetSquadAsync()).Value.HiddenDataMasked);
    }

    [Fact]
    public async Task A_game_that_is_down_is_reported_as_unavailable()
    {
        _game.GetSquadAsync(default!, default, default, default!, default).ThrowsAsyncForAnyArgs(new GameUnavailableException("down"));

        Assert.IsType<GameUnavailableError>((await _service.GetSquadAsync()).Errors.Single());
    }

    private static Player At(int id, params PitchPosition[] positions) => new() { Id = id, Name = $"P{id}", PositionCodes = [.. positions] };

    [Fact]
    public async Task Without_filters_every_player_comes_back_and_nothing_is_warned()
    {
        Returns(At(1, PitchPosition.GK), At(2, PitchPosition.DC), At(3, PitchPosition.ST));

        var squad = (await _service.GetSquadAsync()).Value;

        Assert.Equal([1, 2, 3], squad.Players.Select(p => p.Id));
        Assert.Null(squad.Warnings);
    }

    [Fact]
    public async Task Player_ids_keep_only_those_players_and_warn_of_the_unknown_ones()
    {
        Returns(At(1, PitchPosition.GK), At(2, PitchPosition.DC), At(3, PitchPosition.ST));

        var squad = (await _service.GetSquadAsync(playerIds: [3, 1, 99, 98])).Value;

        Assert.Equal([1, 3], squad.Players.Select(p => p.Id));
        var warning = Assert.Single(squad.Warnings!);
        Assert.Contains("99, 98", warning);
    }

    [Fact]
    public async Task Positions_keep_players_who_can_play_any_of_them()
    {
        Returns(At(1, PitchPosition.GK), At(2, PitchPosition.DC, PitchPosition.DM), At(3, PitchPosition.DL, PitchPosition.WBL), At(4, PitchPosition.ST));

        var squad = (await _service.GetSquadAsync(positions: ["dl", " DM "])).Value;

        Assert.Equal([2, 3], squad.Players.Select(p => p.Id));
    }

    [Fact]
    public async Task Players_whose_positions_were_not_read_are_named_in_a_warning_when_filtering_by_position()
    {
        Returns(At(1, PitchPosition.DC), new Player { Id = 2, Name = "Unread" });

        var squad = (await _service.GetSquadAsync(positions: ["DC"])).Value;

        Assert.Equal([1], squad.Players.Select(p => p.Id));
        Assert.Contains("Unread", Assert.Single(squad.Warnings!));
    }

    [Fact]
    public async Task Ids_and_positions_must_both_hold()
    {
        Returns(At(1, PitchPosition.DC), At(2, PitchPosition.DC), At(3, PitchPosition.ST));

        var squad = (await _service.GetSquadAsync(playerIds: [2, 3], positions: ["DC"])).Value;

        Assert.Equal([2], squad.Players.Select(p => p.Id));
    }

    [Theory]
    [InlineData("LB")]
    [InlineData("3")]
    [InlineData("DL,DR")]
    public async Task An_unknown_position_is_refused_with_the_valid_codes(string position)
    {
        var result = await _service.GetSquadAsync(positions: [position]);

        var error = Assert.IsType<ValidationError>(result.Errors.Single());
        Assert.Equal("positions", error.PropertyName);
        Assert.Contains("WBL", error.ErrorMessages.Single());
        await _game.DidNotReceiveWithAnyArgs().GetSquadAsync(default!, default, default, default!, default);
    }

    [Fact]
    public async Task Narrowing_the_players_does_not_make_the_game_look_masked()
    {
        Returns(Plain(), WithAbility());

        var squad = (await _service.GetSquadAsync(includeHidden: true, playerIds: [1])).Value;

        Assert.Single(squad.Players);
        Assert.False(squad.HiddenDataMasked);
    }
}
