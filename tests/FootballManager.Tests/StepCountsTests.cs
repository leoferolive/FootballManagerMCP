using FootballManager.Domain.Tactics.Editing;
using FootballManager.Domain.Writes;
using Mapster;
using FootballManager.Api.Responses.Tactics.Editing;
using FootballManager.Api.Responses.Scouting;
using FootballManager.Api.Responses.Trials;
using FootballManager.Domain.Scouting;

namespace FootballManager.Tests;

public class StepCountsTests
{
    [Fact]
    public void The_summary_lists_the_states_in_use_and_leaves_out_the_others()
    {
        var counts = StepCounts.Of(
        [
            EditStepStatus.Done, EditStepStatus.Done, EditStepStatus.Done, EditStepStatus.Failed,
            EditStepStatus.Skipped, EditStepStatus.Skipped, EditStepStatus.Skipped, EditStepStatus.Skipped, EditStepStatus.Skipped
        ]);

        Assert.Equal("3 Done, 1 Failed, 5 Skipped", counts.Describe());
        Assert.Equal(0, counts.Planned);
    }

    [Fact]
    public void Unchanged_steps_are_counted_apart_from_the_skipped()
    {
        var counts = StepCounts.Of([EditStepStatus.Done, EditStepStatus.Unchanged, EditStepStatus.Unchanged]);

        Assert.Equal("1 Done, 2 Unchanged", counts.Describe());
        Assert.Equal((0, 2), (counts.Skipped, counts.Unchanged));
    }

    [Fact]
    public void A_dry_run_counts_its_steps_as_planned()
    {
        Assert.Equal("2 Planned", StepCounts.Of([EditStepStatus.Planned, EditStepStatus.Planned]).Describe());
    }

    [Fact]
    public void No_steps_is_said_so()
    {
        Assert.Equal("No steps", StepCounts.Of([]).Describe());
    }

    [Fact]
    public void The_tactic_response_carries_the_summary_and_the_counts_and_keeps_every_step()
    {
        var edit = new TacticEdit
        {
            Slot = 2,
            Applied = true,
            Steps =
            [
                new TacticEditStep { Action = "Style", Status = EditStepStatus.Done },
                new TacticEditStep { Action = "Mentality", Status = EditStepStatus.Failed, Detail = "The game holds Cautious instead." },
                new TacticEditStep { Action = "Team instruction", Status = EditStepStatus.Skipped }
            ]
        };
        var config = new TypeAdapterConfig();
        new Api.Mappings.MappingConfig().Register(config);

        var response = edit.Adapt<TacticEditResponse>(config);

        Assert.Equal("1 Done, 1 Failed, 1 Skipped", response.Summary);
        Assert.Equal((0, 1, 1, 1), (response.Counts.Planned, response.Counts.Done, response.Counts.Failed, response.Counts.Skipped));
        Assert.Equal(3, response.Steps.Count);
    }

    [Theory]
    [InlineData(new[] { EditStepStatus.Failed, EditStepStatus.Skipped }, false)]
    [InlineData(new[] { EditStepStatus.Planned }, false)]
    [InlineData(new[] { EditStepStatus.Done, EditStepStatus.Skipped }, true)]
    [InlineData(new[] { EditStepStatus.Unknown, EditStepStatus.Skipped }, true)]
    public void A_write_reached_the_game_when_a_step_is_done_or_unknown(EditStepStatus[] statuses, bool written)
    {
        Assert.Equal(written, StepCounts.Of(statuses).AnyWritten);
    }

    [Fact]
    public void A_player_whose_change_is_unconfirmed_says_so_and_the_others_leave_it_out()
    {
        var config = new TypeAdapterConfig();
        new Api.Mappings.MappingConfig().Register(config);
        var unconfirmed = new PlayerScoutingChange { Applied = true, Unconfirmed = true, PlayerId = 1, PlayerName = "One", Choice = "x" };
        var confirmed = new PlayerScoutingChange { Applied = true, PlayerId = 2, PlayerName = "Two", Choice = "x" };

        Assert.True(unconfirmed.Adapt<PlayerScoutingChangeResponse>(config).Unconfirmed);
        Assert.Null(confirmed.Adapt<PlayerScoutingChangeResponse>(config).Unconfirmed);
        Assert.True(unconfirmed.Adapt<TeamScoutedPlayerResponse>(config).Unconfirmed);
        Assert.Null(confirmed.Adapt<TeamScoutedPlayerResponse>(config).Unconfirmed);
        Assert.True(unconfirmed.Adapt<TrialPlayerResponse>(config).Unconfirmed);
        Assert.Null(confirmed.Adapt<TrialPlayerResponse>(config).Unconfirmed);
    }
}
