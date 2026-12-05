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

public class InboxServiceTests
{
    private readonly IInboxGameClient _game = Substitute.For<IInboxGameClient>();
    private readonly InboxService _service;

    public InboxServiceTests()
    {
        _service = new InboxService(_game);
        _game.GetInboxAsync(default, default, default, default, default).ReturnsForAnyArgs(new Inbox { Total = 3 });
    }

    [Theory]
    [InlineData(0)]
    [InlineData(InboxService.MaxLimit + 1)]
    public async Task A_limit_out_of_range_is_refused(int limit)
    {
        var result = await _service.GetInboxAsync(limit: limit);

        Assert.Equal("limit", Assert.IsType<ValidationError>(result.Errors.Single()).PropertyName);
        await _game.DidNotReceiveWithAnyArgs().GetInboxAsync(default, default, default, default, default);
    }

    [Fact]
    public async Task A_negative_skip_is_refused()
    {
        var result = await _service.GetInboxAsync(skip: -1);

        Assert.Equal("skip", Assert.IsType<ValidationError>(result.Errors.Single()).PropertyName);
    }

    [Fact]
    public async Task The_defaults_ask_for_a_page_of_the_default_size()
    {
        var result = await _service.GetInboxAsync();

        Assert.Equal(3, result.Value.Total);
        await _game.Received(1).GetInboxAsync(false, 0, InboxService.DefaultLimit, false, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task What_was_asked_for_reaches_the_game_in_its_own_order()
    {
        await _service.GetInboxAsync(unreadOnly: true, limit: InboxService.MaxLimit, skip: 20, includeArticles: true);

        await _game.Received(1).GetInboxAsync(true, 20, InboxService.MaxLimit, true, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_game_that_is_down_is_reported_as_unavailable()
    {
        _game.GetInboxAsync(default, default, default, default, default).ReturnsForAnyArgs<Task<Inbox>>(_ => throw new GameUnavailableException("down"));

        Assert.IsType<GameUnavailableError>((await _service.GetInboxAsync()).Errors.Single());
    }
}
