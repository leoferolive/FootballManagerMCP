using FootballManager.Infrastructure.Clients;
using FootballManager.Infrastructure.Dtos.Tactics.Editing;

namespace FootballManager.Tests;

// Read and write share one vocabulary: whatever name the tactic holds for a team instruction, get_tactics reports a key
// set_tactic accepts (or none), including the game's own "...None" resets that the tactics screen lists differently.
public class TeamInstructionKeyTests
{
    // The tactics screen's options per instruction, as the plugin's /instructions lists them.
    private static readonly Dictionary<string, string[]> Catalog = new()
    {
        ["AttackingTransition"] = ["AttackTransitionHoldShape", "AttackingTransitionNone", "AttackTransitionCounter"],
        ["TeamWidth"] = ["SetupMuchNarrowerInPossession", "SetupNarrowerInPossession", "TeamWidthNone", "SetupWiderInPossession", "SetupMuchWiderInPossession"],
        ["BuildUpStrategy"] = ["PlayThroughPress", "BuildUpStrategyNone", "BypassPress"],
        ["CreativeFreedom"] = ["BeMoreDisciplined", "CreativeFreedomNone", "BeMoreExpressive"],
        ["CrossingStyle"] = ["CrossingNone", "FloatCrosses", "WhippedCrosses", "LowCrosses"],
        ["Dribbling"] = ["DribbleLess", "DribblingNone", "RunAtDefence"],
        ["GoalkeeperDistributionSpeed"] = ["GKDistributionPaceSlow", "GKDistributionPaceNone", "GKDistributionPaceQuick"],
        ["GoalkeeperDistributionTarget"] = ["GKDistributionTargetNone", "GKDistributionTargetCentrebacks", "GKDistributionTargetFullbacks", "GKDistributionTargetFlanks", "GKDistributionTargetPlaymaker", "GKDistributionTargetTargetman", "GKDistributionTargetClearOppositionDefence"],
        ["GoalKicks"] = ["GoalKicksShort", "GoalKicksNone", "GoalKicksLong"],
        ["PassingDirectness"] = ["PassingStyleMuchShorter", "PassingStyleShorter", "PassingDirectnessNone", "PassingStyleMoreDirect", "PassingStyleMuchMoreDirect"],
        ["PassReception"] = ["PassingReceptionIntoFeet", "PassReceptionNone", "PassingReceptionIntoSpace"],
        ["Patience"] = ["HitEarlyCrosses", "PatienceNone", "WorkBallIntoBox"],
        ["PlayForSetPieces"] = ["PlayForSetPiecesNone", "PlayForSetPieces"],
        ["ProgressThrough"] = ["ProgressThroughNone", "FocusPlayDownTheMiddle", "FocusPlayDownTheLeftFlank", "FocusPlayDownTheRightFlank", "FocusPlayDownBothFlanks"],
        ["ShotsFromDistance"] = ["ShotsFromDistanceStayPatient", "ShotsFromDistanceNone", "ShotsFromDistanceShootOnSight"],
        ["SupportingRuns"] = ["LookForUnderlapNone", "LookForUnderlapLeft", "LookForUnderlapRight", "LookForUnderlapBoth"],
        ["SupportingRunsSecondary"] = ["LookForOverlapNone", "LookForOverlapLeft", "LookForOverlapRight", "LookForOverlapBoth"],
        ["Tempo"] = ["MuchLowerTempo", "LowerTempo", "TempoNone", "HigherTempo", "MuchHigherTempo"],
        ["TimeWasting"] = ["WasteTimeLessOften", "WasteTimeStandard", "WasteTimeMoreOften"],
        ["CrossEngagement"] = ["CrossStop", "CrossEngagementNone", "CrossInvite"],
        ["DefensiveLine"] = ["DefensiveLineMuchDeeper", "DefensiveLineDeeper", "DefensiveLineStandard", "DefensiveLineHigherDefensiveLine", "DefensiveLineMuchHigher"],
        ["DefensiveLineBehaviour"] = ["HoldLine", "DefensiveLineSecondaryStandard", "DropOff"],
        ["DefensiveTransition"] = ["DefenceTransitionRegroup", "DefensiveTransitionNone", "DefenceTransitionCounterpress"],
        ["LineOfEngagement"] = ["LineOfEngagementLow", "LineOfEngagementMid", "LineOfEngagementHigh"],
        ["PressingTrap"] = ["PressingTrapIn", "PressingTrapNone", "PressingTrapOut"],
        ["PreventShortGKDistribution"] = ["PreventShortGKDistributionNone", "PreventShortGKDistribution"],
        ["Tackling"] = ["StayOnFeet", "TacklingNone", "GetStuckIn"],
        ["PressingTrigger"] = ["PressingIntensityMuchLower", "PressingIntensityLower", "PressingIntensityNone", "PressingIntensityHigher", "PressingIntensityMuchHigher"]
    };

    private static BridgeTeamInstructionDto Entry(string instruction)
    {
        return new BridgeTeamInstructionDto
        {
            Instruction = instruction,
            Options = Catalog[instruction].Select((option, index) => new BridgeInstructionOptionDto { Option = option, Id = (ulong)(index + 1) }).ToList()
        };
    }

    public static TheoryData<string> Instructions()
    {
        var data = new TheoryData<string>();

        foreach (var instruction in Catalog.Keys)
        {
            data.Add(instruction);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Instructions))]
    public void Every_option_the_screen_lists_reads_back_as_itself(string instruction)
    {
        var entry = Entry(instruction);

        foreach (var option in entry.Options)
        {
            Assert.Equal(option.Option, TeamInstructionReader.OptionKey(entry, option.Id));
            Assert.Equal(option.Option, TeamInstructionReader.Listed(entry, option.Option));
        }
    }

    [Theory]
    [MemberData(nameof(Instructions))]
    public void A_none_the_game_holds_under_its_own_name_reads_as_a_key_the_writer_accepts(string instruction)
    {
        var entry = Entry(instruction);
        var keys = entry.Options.Select(option => option.Option).ToList();

        // The group's own reset ("CrossingStyleNone") and the name of its screen option ("CrossingNone").
        foreach (var held in new[] { instruction + "None", instruction.Replace("Style", string.Empty) + "None" })
        {
            var read = TeamInstructionReader.Listed(entry, held);

            Assert.True(read is null || keys.Contains(read), $"{instruction}: held {held} reads as {read}, which set_tactic rejects.");
        }
    }

    [Fact]
    public void The_crossing_reset_reads_as_the_screens_none_option()
    {
        Assert.Equal("CrossingNone", TeamInstructionReader.Listed(Entry("CrossingStyle"), "CrossingStyleNone"));
    }

    [Fact]
    public void A_held_value_the_screen_does_not_list_is_named_for_the_write_to_compare()
    {
        var entry = Entry("CrossingStyle");
        var names = new Dictionary<string, string?> { ["9001"] = "CrossingStyleNone", ["9002"] = "SomethingElse", ["9003"] = null };

        Assert.Equal("CrossingNone", TeamInstructionReader.Written(entry, 9001, names));
        Assert.Equal("SomethingElse", TeamInstructionReader.Written(entry, 9002, names));
        Assert.Equal("9003", TeamInstructionReader.Written(entry, 9003, names));
        Assert.Equal("FloatCrosses", TeamInstructionReader.Written(entry, 2, names));
        Assert.Null(TeamInstructionReader.Written(entry, null, names));
        Assert.Equal([9001UL, 9002UL], TeamInstructionReader.Unlisted(entry, [9001, 2, null, 9002]));
    }

    [Fact]
    public void A_held_reset_with_no_none_option_still_reads_as_something_a_write_does_not_match()
    {
        var entry = Entry("DefensiveLine");
        var names = new Dictionary<string, string?> { ["9001"] = "DefensiveLineNone" };

        // Read: no instruction. Written: the name, so it is never taken for the option that was asked for.
        Assert.Null(TeamInstructionReader.Key(entry, 9001, names));
        Assert.Equal("DefensiveLineNone", TeamInstructionReader.Written(entry, 9001, names));
    }

    [Fact]
    public void An_id_the_game_names_nothing_reads_as_no_instruction()
    {
        Assert.Null(TeamInstructionReader.Key(Entry("CrossingStyle"), 9003, new Dictionary<string, string?> { ["9003"] = null }));
    }

    [Fact]
    public void A_none_with_no_none_option_on_the_screen_reads_as_no_instruction()
    {
        Assert.Null(TeamInstructionReader.Listed(Entry("DefensiveLine"), "DefensiveLineNone"));
        Assert.Null(TeamInstructionReader.Listed(Entry("LineOfEngagement"), "LineOfEngagementNone"));
    }
}
