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

public class DatabaseSearchServiceTests
{
    private readonly IDatabaseSearchGameClient _game = Substitute.For<IDatabaseSearchGameClient>();
    private readonly DatabaseSearchService _service;

    public DatabaseSearchServiceTests()
    {
        _service = new DatabaseSearchService(_game);
        _game.SearchAsync(default!, default!, default, default).ReturnsForAnyArgs(new DatabaseSearch { Query = "x", Total = 1 });
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_blank_text_is_refused_without_asking_the_game(string? query)
    {
        var result = await _service.SearchAsync(query);

        var error = Assert.IsType<ValidationError>(result.Errors.Single());
        Assert.Equal("query", error.PropertyName);
        await _game.DidNotReceiveWithAnyArgs().SearchAsync(default!, default!, default, default);
    }

    [Fact]
    public async Task A_text_over_the_limit_is_refused_but_one_at_the_limit_is_not()
    {
        Assert.True((await _service.SearchAsync(new string('a', DatabaseSearchService.MaxQueryLength + 1))).IsFailed);
        Assert.True((await _service.SearchAsync(new string('a', DatabaseSearchService.MaxQueryLength))).IsSuccess);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(DatabaseSearchService.MaxLimit + 1)]
    public async Task A_limit_out_of_range_is_refused(int limit)
    {
        var result = await _service.SearchAsync("Real Vilanova", limit: limit);

        Assert.Equal("limit", Assert.IsType<ValidationError>(result.Errors.Single()).PropertyName);
    }

    [Fact]
    public async Task The_text_is_trimmed_and_the_defaults_are_filled_in()
    {
        await _service.SearchAsync("  Real Vilanova  ");

        await _game.Received(1).SearchAsync("Real Vilanova", Arg.Is<IReadOnlyCollection<DatabaseRecordKind>>(k => k.Count == 0), DatabaseSearchService.DefaultLimit, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task The_kinds_and_limit_asked_for_reach_the_game()
    {
        DatabaseRecordKind[] kinds = [DatabaseRecordKind.Club, DatabaseRecordKind.Staff];

        await _service.SearchAsync("Real Vilanova", kinds, DatabaseSearchService.MaxLimit);

        await _game.Received(1).SearchAsync("Real Vilanova", kinds, DatabaseSearchService.MaxLimit, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_game_that_is_down_is_reported_as_unavailable()
    {
        _game.SearchAsync(default!, default!, default, default).ReturnsForAnyArgs<Task<DatabaseSearch>>(_ => throw new GameUnavailableException("down"));

        var result = await _service.SearchAsync("Real Vilanova");

        Assert.IsType<GameUnavailableError>(result.Errors.Single());
    }

    [Fact]
    public async Task A_game_that_rejects_the_search_is_reported_as_a_validation_error()
    {
        _game.SearchAsync(default!, default!, default, default).ReturnsForAnyArgs<Task<DatabaseSearch>>(_ => throw new GameRejectedException("no screen"));

        var result = await _service.SearchAsync("Real Vilanova");

        var error = Assert.IsType<ValidationError>(result.Errors.Single());
        Assert.Equal("game", error.PropertyName);
        Assert.Contains("no screen", error.ErrorMessages);
    }
}
