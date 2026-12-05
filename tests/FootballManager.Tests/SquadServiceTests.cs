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
            .ReturnsForAnyArgs(_ => new Squad { TeamName = "Ituano", Players = [.. players] });
    }

    private static Player Plain() => new() { Id = 1, Name = "A" };

    private static Player WithAbility() => new() { Id = 2, Name = "B", CurrentAbility = 120 };

    [Fact]
    public async Task Without_attributes_none_are_asked_for()
    {
        Returns(Plain());

        await _service.GetSquadAsync();

        await _game.Received(1).GetSquadAsync(
            Arg.Is<IReadOnlyCollection<AttributeDefinition>>(a => a.Count == 0), false, false, Arg.Is<IReadOnlyCollection<PlayerStatGroup>>(g => g.Count == 0), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Visible_attributes_never_include_the_hidden_ones()
    {
        Returns(Plain());

        await _service.GetSquadAsync(includeAttributes: true, includeStats: true);

        await _game.Received(1).GetSquadAsync(
            Arg.Is<IReadOnlyCollection<AttributeDefinition>>(a => a.Count == PlayerAttributes.Visible.Count && a.All(d => !d.IsHidden)),
            false, true, Arg.Any<IReadOnlyCollection<PlayerStatGroup>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Hidden_values_are_asked_for_only_when_requested()
    {
        Returns(WithAbility());

        await _service.GetSquadAsync(includeHidden: true);

        await _game.Received(1).GetSquadAsync(
            Arg.Is<IReadOnlyCollection<AttributeDefinition>>(a => a.Count == PlayerAttributes.Hidden.Count && a.All(d => d.IsHidden)),
            true, false, Arg.Any<IReadOnlyCollection<PlayerStatGroup>>(), Arg.Any<CancellationToken>());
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
}
