using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Application.Services;
using FootballManager.Domain.Scouting;
using NSubstitute;

namespace FootballManager.Tests;

public class ScoutingEditingServiceTests
{
    private const int PlayerId = 7;

    private readonly IScoutingEditorGameClient _editor = Substitute.For<IScoutingEditorGameClient>();
    private readonly IScoutingGameClient _scouting = Substitute.For<IScoutingGameClient>();
    private readonly ScoutingEditingService _editing;

    public ScoutingEditingServiceTests()
    {
        _editing = new ScoutingEditingService(_editor, _scouting);
    }

    [Fact]
    public async Task Any_scout_with_one_blocked_duration_still_sends_any_scout()
    {
        GivePlayer();
        var menu = ScoutMenu(people: 3);
        menu[0].Children[(int)ScoutingDuration.OneMatch].CanRun = false;
        _editor.GetMenuAsync(PlayerId, PlayerMenuAction.AssignScout, Arg.Any<CancellationToken>()).Returns(menu);

        var change = (await _editing.ScoutPlayerAsync(PlayerId, null, ScoutingDuration.OneWeek, apply: false)).Value;

        Assert.Equal("Any scout > OneWeek", change.Choice);
    }

    // Six people is as many as the durations a player without a club gets: the people group must not pass for any scout.
    [Fact]
    public async Task Any_scout_is_not_taken_for_the_people_group_when_both_hold_six_children()
    {
        GivePlayer();
        var menu = ScoutMenu(people: 6);
        menu[0].Children[(int)ScoutingDuration.OneMatch].CanRun = false;
        _editor.GetMenuAsync(PlayerId, PlayerMenuAction.AssignScout, Arg.Any<CancellationToken>()).Returns(menu);

        var change = (await _editing.ScoutPlayerAsync(PlayerId, null, ScoutingDuration.OneMonth, apply: false)).Value;

        Assert.Equal("Any scout > OneMonth", change.Choice);
    }

    [Fact]
    public async Task Asking_for_the_blocked_duration_is_refused_plainly()
    {
        GivePlayer();
        var menu = ScoutMenu(people: 3);
        menu[0].Children[(int)ScoutingDuration.OneMatch].CanRun = false;
        _editor.GetMenuAsync(PlayerId, PlayerMenuAction.AssignScout, Arg.Any<CancellationToken>()).Returns(menu);

        var result = await _editing.ScoutPlayerAsync(PlayerId, null, ScoutingDuration.OneMatch, apply: false);

        Assert.True(result.IsFailed);
        Assert.Contains("The game won't take", string.Join(" ", result.Errors.OfType<ValidationError>().SelectMany(error => error.ErrorMessages)));
    }

    [Fact]
    public async Task A_named_scout_is_still_found_below_the_people_group()
    {
        GivePlayer();
        var menu = ScoutMenu(people: 3);
        menu[0].Children[(int)ScoutingDuration.OneMatch].CanRun = false;
        _editor.GetMenuAsync(PlayerId, PlayerMenuAction.AssignScout, Arg.Any<CancellationToken>()).Returns(menu);

        var change = (await _editing.ScoutPlayerAsync(PlayerId, "Scout 2", ScoutingDuration.OneWeek, apply: false)).Value;

        Assert.Equal("Scouts > Scout 2 > OneWeek", change.Choice);
    }

    private void GivePlayer()
    {
        _editor.FindPlayerAsync(PlayerId, Arg.Any<CancellationToken>()).Returns(new ScoutedPlayer { Id = PlayerId, Name = "Some Player" });
    }

    // The game's order: any scout (children are the durations), then the people group, each person with the durations.
    private static List<MenuEntry> ScoutMenu(int people)
    {
        return
        [
            new MenuEntry { Label = "Any scout", Children = Durations() },
            new MenuEntry
            {
                Label = "Scouts",
                Children = Enumerable.Range(1, people).Select(i => new MenuEntry { Label = $"Scout {i}", CanRun = true, Children = Durations() }).ToList()
            }
        ];
    }

    private static List<MenuEntry> Durations()
    {
        return Enum.GetValues<ScoutingDuration>().Select(duration => new MenuEntry { Label = duration.ToString(), CanRun = true }).ToList();
    }
}
