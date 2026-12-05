using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.Services;
using FootballManager.Domain.Tactics.Editing;
using NSubstitute;
using FootballManager.Domain.Writes;

namespace FootballManager.Tests;

/// <summary>A cancelled set_tactic: free before the first write, between steps after it, never in the middle of one.</summary>
public class TacticCancellationTests
{
    private readonly ITacticEditorGameClient _game = Substitute.For<ITacticEditorGameClient>();
    private readonly TacticEditingService _editing;
    private readonly CancellationTokenSource _client = new();

    public TacticCancellationTests()
    {
        _game.GetOptionsAsync(Arg.Any<CancellationToken>()).Returns(new TacticOptions
        {
            ActiveSlot = 1,
            Styles = [new("Gegenpress", null)],
            Mentalities = [new("Attacking", null)]
        });
        _game.GetTacticAsync(Arg.Any<CancellationToken>()).Returns(_ => Tactic());
        _editing = new TacticEditingService(_game);
    }

    private static TacticChanges StyleThenMentality()
    {
        return new TacticChanges { Slot = 1, Style = "Gegenpress", Mentality = "Attacking" };
    }

    [Fact]
    public async Task Cancelled_before_the_first_write_it_cancels_and_writes_nothing()
    {
        await _client.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => _editing.SetTacticAsync(StyleThenMentality(), apply: true, _client.Token));

        await _game.DidNotReceiveWithAnyArgs().SetStyleAsync(default!, default);
        await _game.DidNotReceiveWithAnyArgs().SetMentalityAsync(default!, default);
    }

    [Fact]
    public async Task Cancelled_during_the_first_write_that_write_finishes_and_the_rest_is_skipped_and_reported()
    {
        _game.SetStyleAsync("Gegenpress", Arg.Any<CancellationToken>()).Returns(_ =>
        {
            _client.Cancel();
            return new WriteOutcome(null, "Gegenpress");
        });

        var edit = (await _editing.SetTacticAsync(StyleThenMentality(), apply: true, _client.Token)).Value;

        Assert.Equal([("Style", EditStepStatus.Done), ("Mentality", EditStepStatus.Skipped)],
            edit.Steps.Select(step => (step.Action, step.Status)));
        Assert.Contains(edit.Notes, note => note.Contains("cancelled") && note.Contains("get_tactics"));
        await _game.DidNotReceiveWithAnyArgs().SetMentalityAsync(default!, default);
    }

    [Fact]
    public async Task Cancelled_during_a_write_the_game_didnt_answer_the_run_is_logged()
    {
        var logger = new RecordingLogger<TacticEditingService>();
        _game.SetStyleAsync("Gegenpress", Arg.Any<CancellationToken>()).Returns<WriteOutcome>(_ =>
        {
            _client.Cancel();
            throw new GameUnavailableException("timeout");
        });

        var edit = (await new TacticEditingService(_game, logger).SetTacticAsync(StyleThenMentality(), apply: true, _client.Token)).Value;

        Assert.Equal("1 Unknown, 1 Skipped", edit.Summary);
        Assert.Contains(logger.Entries, entry => entry.Message.Contains("set_tactic") && entry.Message.Contains("1 Unknown, 1 Skipped"));
    }

    [Fact]
    public async Task Writes_never_carry_the_requests_token_so_one_in_flight_cant_be_cut_off()
    {
        _game.SetStyleAsync("Gegenpress", Arg.Any<CancellationToken>()).Returns(new WriteOutcome(null, "Gegenpress"));
        _game.SetMentalityAsync("Attacking", Arg.Any<CancellationToken>()).Returns(new WriteOutcome(null, "Attacking"));

        await _editing.SetTacticAsync(StyleThenMentality(), apply: true, _client.Token);

        await _game.Received(1).SetStyleAsync("Gegenpress", Arg.Is<CancellationToken>(token => !token.CanBeCanceled));
        await _game.Received(1).SetMentalityAsync("Attacking", Arg.Is<CancellationToken>(token => !token.CanBeCanceled));
    }

    [Fact]
    public async Task A_read_cancelled_after_a_write_still_reports_what_was_applied()
    {
        // The real game client throws when its token is cancelled; so does the read that follows the style write.
        _game.GetTacticAsync(Arg.Any<CancellationToken>()).Returns(call =>
        {
            call.Arg<CancellationToken>().ThrowIfCancellationRequested();
            return Tactic();
        });
        _game.SetStyleAsync("Gegenpress", Arg.Any<CancellationToken>()).Returns(_ =>
        {
            _client.Cancel();
            return new WriteOutcome(null, "Gegenpress");
        });

        var result = await _editing.SetTacticAsync(StyleThenMentality(), apply: true, _client.Token);

        var edit = result.Value;
        Assert.Equal(EditStepStatus.Done, Assert.Single(edit.Steps).Status);
        Assert.Contains(edit.Notes, note => note.Contains("cancelled"));
    }

    [Fact]
    public async Task A_dry_run_cancelled_just_cancels()
    {
        await _client.CancelAsync();
        _game.GetOptionsAsync(Arg.Any<CancellationToken>()).Returns(call =>
        {
            call.Arg<CancellationToken>().ThrowIfCancellationRequested();
            return new TacticOptions();
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => _editing.SetTacticAsync(StyleThenMentality(), apply: false, _client.Token));
    }

    private static EditableTactic Tactic()
    {
        return new EditableTactic
        {
            ActiveSlot = 1,
            Slots = [1, 2, 3],
            Lineup = Enumerable.Range(0, 11).Select(index => new EditableSlot { Index = index, PlayerId = index + 1, PlayerName = $"Player {index + 1}" }).ToList(),
            Squad = Enumerable.Range(1, 20).ToDictionary(id => id, id => $"Player {id}")
        };
    }
}
