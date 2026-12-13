using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Application.Services;
using FootballManager.Domain.Scouting;
using FootballManager.Domain.Tactics;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace FootballManager.Tests;

// The scouting edits that ScoutTeamTests and ShortlistTests leave out: recruitment focuses, shortlists by name, and a
// single player's scouting and shortlist changes.
public class ScoutingEditingServiceTests
{
    private const int PlayerId = 77;

    private readonly IScoutingEditorGameClient _editor = Substitute.For<IScoutingEditorGameClient>();
    private readonly IScoutingGameClient _scouting = Substitute.For<IScoutingGameClient>();
    private readonly ScoutingEditingService _editing;

    private static readonly ScoutingArea Spain = new(1, "Espanha", ScoutingAreaKind.Nation, null);
    private static readonly ScoutingArea Premiership = new(2, "Premiership", ScoutingAreaKind.Competition, "Escocia");
    private static readonly ScoutingArea EnglishPremiership = new(3, "Premiership", ScoutingAreaKind.Competition, "Inglaterra");
    private static readonly ScoutingArea Europe = new(4, "Europa", ScoutingAreaKind.Continent, null);
    private static readonly ScoutingArea SpainRegion = new(5, "Espanha do Sul", ScoutingAreaKind.Region, null);

    public ScoutingEditingServiceTests()
    {
        _editing = new ScoutingEditingService(_editor, _scouting);
        _editor.GetAreasAsync(Arg.Any<CancellationToken>()).Returns([Spain, Premiership, EnglishPremiership, Europe, SpainRegion]);
        _editor.GetFocusChoicesAsync(Arg.Any<CancellationToken>()).Returns(new FocusChoices
        {
            MinAges = [.. Enumerable.Range(15, 20)],
            MaxAges = [.. Enumerable.Range(18, 25)],
            Positions = [new TacticalPosition(PitchPosition.GK), new TacticalPosition(PitchPosition.ST), new TacticalPosition(PitchPosition.DC, PositionSide.Left)]
        });
        _scouting.GetFocusesAsync(Arg.Any<CancellationToken>()).Returns([new RecruitmentFocus { Id = 1, Name = "Laterais" }]);
        _scouting.GetBudgetAsync(Arg.Any<CancellationToken>()).Returns(new ScoutingBudget { Budget = 1000 });
    }

    private static string Messages<T>(FluentResults.Result<T> result)
    {
        Assert.True(result.IsFailed);
        return string.Join(" | ", result.Errors.OfType<ValidationError>().SelectMany(error => error.ErrorMessages));
    }

    private static FocusBrief Brief(Action<FocusBrief>? set = null)
    {
        var brief = new FocusBrief { Name = "Avancados", Areas = ["Espanha"], Positions = ["ST"] };
        set?.Invoke(brief);
        return brief;
    }

    // ---- creating a focus

    [Fact]
    public async Task A_dry_run_of_a_good_brief_returns_the_draft_and_creates_nothing()
    {
        var creation = (await _editing.CreateFocusAsync(Brief(b =>
        {
            b.MinAge = 18;
            b.MaxAge = 23;
            b.MinAbilityStars = 6;
            b.MinPotentialStars = 8;
        }), apply: false)).Value;

        Assert.False(creation.Applied);
        Assert.Equal(["Avancados"], [creation.Draft.Name]);
        Assert.Equal([Spain], creation.Draft.Areas);
        Assert.Equal([new TacticalPosition(PitchPosition.ST)], creation.Draft.Positions);
        Assert.Null(creation.Focus);
        await _editor.DidNotReceiveWithAnyArgs().CreateFocusAsync(default!);
    }

    [Fact]
    public async Task Applying_creates_the_focus_and_returns_what_the_game_shows()
    {
        _editor.CreateFocusAsync(Arg.Any<FocusDraft>(), Arg.Any<CancellationToken>()).Returns(new RecruitmentFocus { Id = 9, Name = "Avancados" });

        var creation = (await _editing.CreateFocusAsync(Brief(), apply: true)).Value;

        Assert.Equal(9, creation.Focus!.Id);
        Assert.Empty(creation.Notes);
    }

    [Fact]
    public async Task A_focus_the_game_does_not_list_yet_is_noted()
    {
        _editor.CreateFocusAsync(Arg.Any<FocusDraft>(), Arg.Any<CancellationToken>()).Returns((RecruitmentFocus?)null);

        var creation = (await _editing.CreateFocusAsync(Brief(), apply: true)).Value;

        Assert.Null(creation.Focus);
        Assert.Contains("doesn't show it under its new settings yet", Assert.Single(creation.Notes));
    }

    [Fact]
    public async Task A_name_is_needed_and_is_trimmed_and_limited_and_unique_ignoring_accents_and_case()
    {
        Assert.Contains("Give the focus a name", Messages(await _editing.CreateFocusAsync(Brief(b => b.Name = "  "), apply: false)));
        Assert.Contains("at most 120", Messages(await _editing.CreateFocusAsync(Brief(b => b.Name = new string('x', 121)), apply: false)));
        Assert.Contains("already has a focus called 'LATERAIS'", Messages(await _editing.CreateFocusAsync(Brief(b => b.Name = " LATERAIS "), apply: false)));
        Assert.Contains("already has a focus called 'Lateráis'", Messages(await _editing.CreateFocusAsync(Brief(b => b.Name = "Lateráis"), apply: false)));

        var trimmed = (await _editing.CreateFocusAsync(Brief(b => b.Name = "  Meias  "), apply: false)).Value;
        Assert.Equal("Meias", trimmed.Draft.Name);
    }

    [Fact]
    public async Task Positions_the_focus_wizard_does_not_take_are_refused_with_the_ones_it_does()
    {
        var result = await _editing.CreateFocusAsync(Brief(b => b.Positions = ["AMC", "nonsense"]), apply: false);

        var messages = Messages(result);
        Assert.Contains("'AMC' isn't a position a focus can ask for. It takes: GK, ST, DCL", messages);
        Assert.Contains("'nonsense'", messages);
    }

    [Fact]
    public async Task Repeated_positions_and_areas_count_once()
    {
        var creation = (await _editing.CreateFocusAsync(Brief(b =>
        {
            b.Positions = ["ST", "st"];
            b.Areas = ["Espanha", "nation:espanha"];
        }), apply: false)).Value;

        Assert.Single(creation.Draft.Positions);
        Assert.Single(creation.Draft.Areas);
    }

    [Theory]
    [InlineData(14, null, "minAge")]
    [InlineData(null, 17, "maxAge")]
    [InlineData(null, 43, "maxAge")]
    [InlineData(30, 20, "maxAge")]
    public async Task Ages_outside_the_wizards_or_reversed_are_refused(int? min, int? max, string property)
    {
        var result = await _editing.CreateFocusAsync(Brief(b =>
        {
            b.MinAge = min;
            b.MaxAge = max;
        }), apply: false);

        Assert.Contains(result.Errors.OfType<ValidationError>(), error => error.PropertyName == property);
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(21, null)]
    [InlineData(null, 0)]
    [InlineData(null, 21)]
    public async Task Stars_outside_half_a_star_to_five_are_refused(int? ability, int? potential)
    {
        var result = await _editing.CreateFocusAsync(Brief(b =>
        {
            b.MinAbilityStars = ability;
            b.MinPotentialStars = potential;
        }), apply: false);

        Assert.Contains("run 1 to 20", Messages(result));
    }

    [Fact]
    public async Task A_minimum_ability_above_the_minimum_potential_is_refused()
    {
        var result = await _editing.CreateFocusAsync(Brief(b =>
        {
            b.MinAbilityStars = 9;
            b.MinPotentialStars = 6;
        }), apply: false);

        Assert.Contains("can't be above the minimum potential", Messages(result));
    }

    [Fact]
    public async Task An_area_is_found_by_name_without_accents_by_kind_or_by_group()
    {
        async Task<IReadOnlyList<ScoutingArea>> AreasFor(string text) =>
            (await _editing.CreateFocusAsync(Brief(b => b.Areas = [text]), apply: false)).Value.Draft.Areas;

        Assert.Equal([Europe], await AreasFor("europa"));
        Assert.Equal([Premiership], await AreasFor("Premiership (Escocia)"));
        Assert.Equal([EnglishPremiership], await AreasFor("competition:Premiership (inglaterra)"));
        Assert.Equal([SpainRegion], await AreasFor("region:Espanha"));
        Assert.Equal([SpainRegion], await AreasFor("Espanha do"));
    }

    [Fact]
    public async Task A_name_shared_by_several_areas_asks_for_the_kind_or_group()
    {
        var result = await _editing.CreateFocusAsync(Brief(b => b.Areas = ["Premiership"]), apply: false);

        var messages = Messages(result);
        Assert.Contains("matches several areas", messages);
        Assert.Contains("Competition: Premiership (Escocia)", messages);
        Assert.Contains("Prefix the kind", messages);
    }

    [Fact]
    public async Task An_area_that_is_not_there_or_too_short_to_match_by_part_is_refused()
    {
        Assert.Contains("No scouting area called 'Atlantis'", Messages(await _editing.CreateFocusAsync(Brief(b => b.Areas = ["Atlantis"]), apply: false)));
        Assert.Contains("No scouting area called 'Es'", Messages(await _editing.CreateFocusAsync(Brief(b => b.Areas = ["Es"]), apply: false)));
    }

    [Fact]
    public async Task Every_problem_of_a_brief_is_reported_together_and_nothing_is_created()
    {
        var result = await _editing.CreateFocusAsync(Brief(b =>
        {
            b.Name = "";
            b.Areas = ["Atlantis"];
            b.Positions = ["XX"];
            b.MinAge = 99;
        }), apply: true);

        Assert.Equal(4, result.Errors.Count);
        await _editor.DidNotReceiveWithAnyArgs().CreateFocusAsync(default!);
    }

    [Fact]
    public async Task A_game_that_is_down_or_refuses_the_focus_is_reported()
    {
        _editor.CreateFocusAsync(Arg.Any<FocusDraft>(), Arg.Any<CancellationToken>()).ThrowsAsync(new GameRejectedException("wizard closed"));
        Assert.Contains("wizard closed", Messages(await _editing.CreateFocusAsync(Brief(), apply: true)));

        _editor.GetAreasAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new GameUnavailableException("down"));
        Assert.IsType<GameUnavailableError>((await _editing.CreateFocusAsync(Brief(), apply: true)).Errors.Single());
    }

    // ---- removing a focus

    [Fact]
    public async Task A_focus_is_removed_by_id_only_when_applied()
    {
        var dry = (await _editing.RemoveFocusAsync(1, apply: false)).Value;
        await _editor.DidNotReceiveWithAnyArgs().RemoveFocusAsync(default);

        var applied = (await _editing.RemoveFocusAsync(1, apply: true)).Value;

        Assert.False(dry.Applied);
        Assert.True(applied.Applied);
        Assert.Equal("Laterais", applied.Focus.Name);
        await _editor.Received(1).RemoveFocusAsync(1, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task An_unknown_focus_is_refused_with_the_clubs_focuses()
    {
        var result = await _editing.RemoveFocusAsync(5, apply: true);

        Assert.Contains("No recruitment focus with id 5. The club's focuses: Laterais (id 1)", Messages(result));
        await _editor.DidNotReceiveWithAnyArgs().RemoveFocusAsync(default);
    }

    [Fact]
    public async Task A_club_without_focuses_says_none_when_removing()
    {
        _scouting.GetFocusesAsync(Arg.Any<CancellationToken>()).Returns([]);

        Assert.Contains("focuses: none", Messages(await _editing.RemoveFocusAsync(5, apply: false)));
    }

    [Fact]
    public async Task A_removal_the_game_refuses_or_cannot_reach_is_reported()
    {
        _editor.RemoveFocusAsync(1, Arg.Any<CancellationToken>()).ThrowsAsync(new GameRejectedException("not now"));
        Assert.Contains("not now", Messages(await _editing.RemoveFocusAsync(1, apply: true)));

        _scouting.GetFocusesAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new GameUnavailableException("down"));
        Assert.IsType<GameUnavailableError>((await _editing.RemoveFocusAsync(1, apply: true)).Errors.Single());
    }

    // ---- creating a shortlist

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_blank_shortlist_name_is_refused(string name)
    {
        Assert.Contains("1 to 100 characters", Messages(await _editing.CreateShortlistAsync(name, apply: true)));
    }

    [Fact]
    public async Task A_shortlist_name_over_a_hundred_characters_is_refused_but_a_hundred_is_not()
    {
        _scouting.GetShortlistsAsync(Arg.Any<CancellationToken>()).Returns([]);

        Assert.True((await _editing.CreateShortlistAsync(new string('a', 101), apply: false)).IsFailed);
        Assert.True((await _editing.CreateShortlistAsync(new string('a', 100), apply: false)).IsSuccess);
    }

    [Fact]
    public async Task A_shortlist_name_already_in_use_is_refused_ignoring_case_and_accents()
    {
        _scouting.GetShortlistsAsync(Arg.Any<CancellationToken>()).Returns([new Shortlist { Name = "Laterais Esquerdos" }]);

        Assert.Contains("already a shortlist called 'laterais ESQUERDOS'", Messages(await _editing.CreateShortlistAsync(" laterais ESQUERDOS ", apply: true)));
        await _editor.DidNotReceiveWithAnyArgs().CreateShortlistAsync(default!);
    }

    [Fact]
    public async Task A_dry_run_creates_nothing_and_applying_creates_then_lists_again()
    {
        _scouting.GetShortlistsAsync(Arg.Any<CancellationToken>()).Returns(
            [new Shortlist { Name = "(Predefinida)", IsDefault = true }],
            [new Shortlist { Name = "(Predefinida)", IsDefault = true }],
            [new Shortlist { Name = "(Predefinida)", IsDefault = true }, new Shortlist { Name = "Guarda-redes" }]);

        var dry = (await _editing.CreateShortlistAsync(" Guarda-redes ", apply: false)).Value;
        await _editor.DidNotReceiveWithAnyArgs().CreateShortlistAsync(default!);
        var applied = (await _editing.CreateShortlistAsync("Guarda-redes", apply: true)).Value;

        Assert.False(dry.Applied);
        Assert.Null(dry.Created);
        Assert.Equal("Guarda-redes", dry.Name);
        Assert.True(applied.Created);
        Assert.Equal(2, applied.Shortlists.Count);
        await _editor.Received(1).CreateShortlistAsync("Guarda-redes", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_shortlist_creation_the_game_refuses_or_cannot_reach_is_reported()
    {
        _scouting.GetShortlistsAsync(Arg.Any<CancellationToken>()).Returns([]);
        _editor.CreateShortlistAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).ThrowsAsync(new GameRejectedException("dialog closed"));
        Assert.Contains("dialog closed", Messages(await _editing.CreateShortlistAsync("Nova", apply: true)));

        _scouting.GetShortlistsAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new GameUnavailableException("down"));
        Assert.IsType<GameUnavailableError>((await _editing.CreateShortlistAsync("Nova", apply: true)).Errors.Single());
    }

    // ---- a single player: scouting, shortlisting

    private static MenuEntry Durations(string label, bool canRun = true, string? confirmation = null, bool warning = false)
    {
        return new MenuEntry
        {
            Label = label,
            CanRun = canRun,
            Children = Enum.GetValues<ScoutingDuration>().Select(d => new MenuEntry
            {
                Label = d.ToString(),
                CanRun = true,
                Confirmation = confirmation,
                ConfirmationIsWarning = warning
            }).ToList()
        };
    }

    private static List<MenuEntry> ScoutMenu(string? confirmation = null, bool warning = false)
    {
        // Any scout, then a group of people each with the durations.
        return
        [
            Durations("Qualquer olheiro", confirmation: confirmation, warning: warning),
            new MenuEntry
            {
                Label = "Olheiros",
                CanRun = true,
                Children = [Durations("Ana Silva (Olheiro)"), Durations("Antonio Silva (Olheiro)"), Durations("Bruno Costa (Olheiro)")]
            }
        ];
    }

    private void GivePlayer(string name = "Craque", bool shortlisted = false, bool scouted = false)
    {
        _editor.FindPlayerAsync(PlayerId, Arg.Any<CancellationToken>()).Returns(new ScoutedPlayer
        {
            Id = PlayerId,
            Name = name,
            IsShortlisted = shortlisted,
            IsBeingScouted = scouted
        });
    }

    [Fact]
    public async Task A_dry_run_fails_like_applying_when_the_game_lacks_an_id()
    {
        _editor.EnsurePlayerMenuWritableAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new GameIncompatibleException("The game has no \"X\"."));

        await Assert.ThrowsAsync<GameIncompatibleException>(
            () => _editing.ScoutPlayerAsync(PlayerId, null, ScoutingDuration.OneWeek, apply: false));
        await _editor.DidNotReceiveWithAnyArgs().FindPlayerAsync(default);
    }

    [Fact]
    public async Task A_player_nobody_has_listed_is_refused()
    {
        _editor.FindPlayerAsync(PlayerId, Arg.Any<CancellationToken>()).Returns((ScoutedPlayer?)null);

        var result = await _editing.ScoutPlayerAsync(PlayerId, null, ScoutingDuration.OneWeek, apply: true);

        Assert.Contains("Player 77 isn't in the user's scouting lists", Messages(result));
    }

    [Fact]
    public async Task Any_scout_is_the_menus_first_entry_and_the_duration_is_picked_below_it()
    {
        GivePlayer();
        _editor.GetMenuAsync(PlayerId, PlayerMenuAction.AssignScout, Arg.Any<CancellationToken>()).Returns(ScoutMenu("Costs 100"));

        var change = (await _editing.ScoutPlayerAsync(PlayerId, null, ScoutingDuration.TwoWeeks, apply: false)).Value;

        Assert.Equal("Qualquer olheiro > TwoWeeks", change.Choice);
        Assert.Equal("Costs 100", change.Confirmation);
        Assert.Equal(1000, change.Budget!.Budget);
        Assert.False(change.Applied);
        await _editor.DidNotReceiveWithAnyArgs().RunMenuEntryAsync(default, default, default!);
    }

    [Fact]
    public async Task Applying_runs_the_entry_and_reports_what_the_game_holds_afterwards()
    {
        GivePlayer();
        _editor.GetMenuAsync(PlayerId, PlayerMenuAction.AssignScout, Arg.Any<CancellationToken>()).Returns(ScoutMenu());
        _editor.RunMenuEntryAsync(PlayerId, PlayerMenuAction.AssignScout, Arg.Any<IReadOnlyList<int>>(), Arg.Any<CancellationToken>())
            .Returns(new ScoutedPlayer { Id = PlayerId, Name = "Craque", IsBeingScouted = true });

        var change = (await _editing.ScoutPlayerAsync(PlayerId, null, ScoutingDuration.OneMonth, apply: true)).Value;

        Assert.True(change.Applied);
        Assert.True(change.IsBeingScouted);
        await _editor.Received(1).RunMenuEntryAsync(PlayerId, PlayerMenuAction.AssignScout, Arg.Is<IReadOnlyList<int>>(p => p.SequenceEqual(new[] { 0, 3 })), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_named_scout_is_found_by_the_start_of_the_name_and_its_path_goes_two_levels_down()
    {
        GivePlayer();
        _editor.GetMenuAsync(PlayerId, PlayerMenuAction.AssignScout, Arg.Any<CancellationToken>()).Returns(ScoutMenu("Costs 100"));

        var change = (await _editing.ScoutPlayerAsync(PlayerId, "bruno", ScoutingDuration.OneWeek, apply: false)).Value;

        Assert.Equal("Olheiros > Bruno Costa (Olheiro) > OneWeek", change.Choice);
        // The confirmation sits under "any scout": a named person's own entries don't carry one.
        Assert.Equal("Costs 100", change.Confirmation);
    }

    [Fact]
    public async Task A_scout_name_matching_several_or_none_is_refused_with_the_people_the_game_offers()
    {
        GivePlayer();
        _editor.GetMenuAsync(PlayerId, PlayerMenuAction.AssignScout, Arg.Any<CancellationToken>()).Returns(ScoutMenu());

        var several = Messages(await _editing.ScoutPlayerAsync(PlayerId, "an", ScoutingDuration.OneWeek, apply: false));
        var none = Messages(await _editing.ScoutPlayerAsync(PlayerId, "Zeca", ScoutingDuration.OneWeek, apply: false));

        Assert.Contains("'an' matches Ana Silva (Olheiro), Antonio Silva (Olheiro)", several);
        Assert.Contains("No one called 'Zeca'", none);
        Assert.Contains("Ana Silva (Olheiro)", none);
        Assert.Contains("Bruno Costa (Olheiro)", none);

        var ambiguous = Messages(await _editing.ScoutPlayerAsync(PlayerId, "A", ScoutingDuration.OneWeek, apply: false));
        Assert.Contains("Give the full name", ambiguous);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Bruno")]
    public async Task An_empty_menu_is_reported_as_the_game_not_building_it_not_as_a_missing_scout(string? scout)
    {
        GivePlayer();
        _editor.GetMenuAsync(PlayerId, PlayerMenuAction.AssignScout, Arg.Any<CancellationToken>()).Returns([]);

        var result = await _editing.ScoutPlayerAsync(PlayerId, scout, ScoutingDuration.OneWeek, apply: true);
        var message = Messages(result);

        Assert.True(result.IsFailed);
        Assert.Contains("empty menu", message);
        Assert.Contains("from the player's screen in the game", message);
        Assert.DoesNotContain("may need the player's screen to be open", message);
        Assert.DoesNotContain("name a scout", message);
        Assert.DoesNotContain("The game offers: ", message);
        await _editor.DidNotReceiveWithAnyArgs().RunMenuEntryAsync(default, default, default!);
    }

    [Fact]
    public async Task An_empty_menu_with_an_exhausted_budget_says_the_budget_is_exhausted()
    {
        GivePlayer();
        _editor.GetMenuAsync(PlayerId, PlayerMenuAction.AssignScout, Arg.Any<CancellationToken>()).Returns([]);
        _scouting.GetBudgetAsync(Arg.Any<CancellationToken>()).Returns(new ScoutingBudget { Budget = -5612, SpentThisSeason = 65441 });

        var message = Messages(await _editing.ScoutPlayerAsync(PlayerId, null, ScoutingDuration.OneWeek, apply: false));

        Assert.Contains("scouting budget for the season is exhausted", message);
        Assert.Contains("-71053", message);
        Assert.Contains("budget -5612", message);
        Assert.Contains("raw figure", message);
        Assert.Contains("pounds sterling", message);
        Assert.Contains("likely reason", message);
        Assert.Contains("next season", message);
        Assert.DoesNotContain("player's screen to be open", message);
        await _editor.DidNotReceiveWithAnyArgs().RunMenuEntryAsync(default, default, default!);
    }

    [Fact]
    public async Task An_empty_menu_with_budget_left_keeps_the_neutral_message()
    {
        GivePlayer();
        _editor.GetMenuAsync(PlayerId, PlayerMenuAction.AssignScout, Arg.Any<CancellationToken>()).Returns([]);
        _scouting.GetBudgetAsync(Arg.Any<CancellationToken>()).Returns(new ScoutingBudget { Budget = 1000, SpentThisSeason = 100 });

        var message = Messages(await _editing.ScoutPlayerAsync(PlayerId, null, ScoutingDuration.OneWeek, apply: false));

        Assert.Contains("returned an empty menu", message);
        Assert.DoesNotContain("exhausted", message);
        Assert.DoesNotContain("player's screen to be open", message);
    }

    [Fact]
    public async Task An_empty_menu_with_a_positive_budget_but_negative_remaining_keeps_the_neutral_message()
    {
        GivePlayer();
        _editor.GetMenuAsync(PlayerId, PlayerMenuAction.AssignScout, Arg.Any<CancellationToken>()).Returns([]);
        _scouting.GetBudgetAsync(Arg.Any<CancellationToken>()).Returns(new ScoutingBudget { Budget = 2472, SpentThisSeason = 65441 });

        var message = Messages(await _editing.ScoutPlayerAsync(PlayerId, null, ScoutingDuration.OneWeek, apply: false));

        Assert.Contains("returned an empty menu", message);
        Assert.DoesNotContain("exhausted", message);
    }

    [Fact]
    public async Task An_empty_menu_for_a_player_already_being_scouted_says_so_not_the_budget()
    {
        GivePlayer(scouted: true);
        _editor.GetMenuAsync(PlayerId, PlayerMenuAction.AssignScout, Arg.Any<CancellationToken>()).Returns([]);
        _scouting.GetBudgetAsync(Arg.Any<CancellationToken>()).Returns(new ScoutingBudget { Budget = -5612, SpentThisSeason = 65441 });

        var message = Messages(await _editing.ScoutPlayerAsync(PlayerId, null, ScoutingDuration.OneWeek, apply: false));

        Assert.Contains("already being scouted", message);
        await _scouting.DidNotReceiveWithAnyArgs().GetBudgetAsync(default);
        Assert.DoesNotContain("exhausted", message);
        await _editor.DidNotReceiveWithAnyArgs().RunMenuEntryAsync(default, default, default!);
    }

    [Fact]
    public async Task An_empty_menu_with_an_unreadable_budget_keeps_the_neutral_message()
    {
        GivePlayer();
        _editor.GetMenuAsync(PlayerId, PlayerMenuAction.AssignScout, Arg.Any<CancellationToken>()).Returns([]);
        _scouting.GetBudgetAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new GameUnavailableException("down"));

        var result = await _editing.ScoutPlayerAsync(PlayerId, null, ScoutingDuration.OneWeek, apply: false);
        var message = Messages(result);

        Assert.Contains("returned an empty menu", message);
        Assert.DoesNotContain("exhausted", message);
        Assert.DoesNotContain("player's screen to be open", message);
    }

    [Fact]
    public async Task A_non_empty_menu_reads_the_budget_only_once_for_the_plan_not_to_explain_an_empty_menu()
    {
        GivePlayer();
        _editor.GetMenuAsync(PlayerId, PlayerMenuAction.AssignScout, Arg.Any<CancellationToken>()).Returns(ScoutMenu());
        _scouting.GetBudgetAsync(Arg.Any<CancellationToken>()).Returns(new ScoutingBudget { Budget = -1, SpentThisSeason = 5 });

        var result = await _editing.ScoutPlayerAsync(PlayerId, null, ScoutingDuration.OneWeek, apply: false);

        Assert.True(result.IsSuccess);
        await _scouting.Received(1).GetBudgetAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task An_empty_shortlist_menu_keeps_its_own_message_not_the_scout_one()
    {
        GivePlayer(shortlisted: true);
        _editor.GetMenuAsync(PlayerId, PlayerMenuAction.RemoveFromShortlist, Arg.Any<CancellationToken>()).Returns([]);
        _editor.GetMenuAsync(PlayerId, PlayerMenuAction.AddToShortlist, Arg.Any<CancellationToken>()).Returns([]);

        var off = Messages(await _editing.UnshortlistPlayerAsync(PlayerId, apply: true));
        var on = Messages(await _editing.ShortlistPlayerAsync(PlayerId, null, ShortlistDuration.Indefinitely, apply: true));

        Assert.Contains("no entry to take him off the shortlist", off);
        Assert.Contains("no entry to shortlist him", on);
        Assert.DoesNotContain("scout", off + on);
    }

    [Fact]
    public async Task A_menu_without_any_scout_entry_needs_a_named_scout()
    {
        GivePlayer();
        _editor.GetMenuAsync(PlayerId, PlayerMenuAction.AssignScout, Arg.Any<CancellationToken>()).Returns([new MenuEntry { Label = "x", CanRun = true }]);

        Assert.Contains("name a scout", Messages(await _editing.ScoutPlayerAsync(PlayerId, null, ScoutingDuration.OneWeek, apply: false)));
    }

    [Fact]
    public async Task Any_scout_with_one_blocked_duration_still_sends_any_scout()
    {
        GivePlayer();
        var menu = ScoutMenu();
        menu[0].Children[(int)ScoutingDuration.OneMatch].CanRun = false;
        _editor.GetMenuAsync(PlayerId, PlayerMenuAction.AssignScout, Arg.Any<CancellationToken>()).Returns(menu);

        var change = (await _editing.ScoutPlayerAsync(PlayerId, null, ScoutingDuration.OneWeek, apply: false)).Value;

        Assert.Equal("Qualquer olheiro > OneWeek", change.Choice);
    }

    // Six people is as many as the durations a player without a club gets: the people group must not pass for any scout.
    [Fact]
    public async Task Any_scout_is_not_taken_for_the_people_group_when_both_hold_six_children()
    {
        GivePlayer();
        var menu = ScoutMenu();
        menu[0].Children[(int)ScoutingDuration.OneMatch].CanRun = false;
        menu[1].Children.AddRange([Durations("Carla Dias (Olheiro)"), Durations("Davi Melo (Olheiro)"), Durations("Elisa Pinto (Olheiro)")]);
        _editor.GetMenuAsync(PlayerId, PlayerMenuAction.AssignScout, Arg.Any<CancellationToken>()).Returns(menu);

        var change = (await _editing.ScoutPlayerAsync(PlayerId, null, ScoutingDuration.OneMonth, apply: false)).Value;

        Assert.Equal("Qualquer olheiro > OneMonth", change.Choice);
    }

    [Fact]
    public async Task Asking_for_the_blocked_duration_of_any_scout_is_refused_plainly()
    {
        GivePlayer();
        var menu = ScoutMenu();
        menu[0].Children[(int)ScoutingDuration.OneMatch].CanRun = false;
        _editor.GetMenuAsync(PlayerId, PlayerMenuAction.AssignScout, Arg.Any<CancellationToken>()).Returns(menu);

        Assert.Contains("won't take 'OneMatch'", Messages(await _editing.ScoutPlayerAsync(PlayerId, null, ScoutingDuration.OneMatch, apply: false)));
    }

    [Fact]
    public async Task A_named_scout_is_still_found_when_any_scout_has_a_blocked_duration()
    {
        GivePlayer();
        var menu = ScoutMenu();
        menu[0].Children[(int)ScoutingDuration.OneMatch].CanRun = false;
        _editor.GetMenuAsync(PlayerId, PlayerMenuAction.AssignScout, Arg.Any<CancellationToken>()).Returns(menu);

        var change = (await _editing.ScoutPlayerAsync(PlayerId, "Bruno", ScoutingDuration.OneWeek, apply: false)).Value;

        Assert.Equal("Olheiros > Bruno Costa (Olheiro) > OneWeek", change.Choice);
    }

    [Fact]
    public async Task A_player_without_a_club_is_not_offered_matches_to_be_watched_for()
    {
        GivePlayer();
        var menu = ScoutMenu();
        menu[0].Children = menu[0].Children.Take((int)ScoutingDuration.OneMatch).ToList();
        _editor.GetMenuAsync(PlayerId, PlayerMenuAction.AssignScout, Arg.Any<CancellationToken>()).Returns(menu);

        Assert.Contains("needs a club's matches", Messages(await _editing.ScoutPlayerAsync(PlayerId, null, ScoutingDuration.TwoMatches, apply: false)));
        Assert.True((await _editing.ScoutPlayerAsync(PlayerId, null, ScoutingDuration.ThreeMonths, apply: false)).IsSuccess);
    }

    [Fact]
    public async Task A_menu_with_other_durations_than_expected_or_one_that_cannot_run_is_refused()
    {
        GivePlayer();
        var odd = ScoutMenu();
        odd[0].Children = odd[0].Children.Take(3).ToList();
        _editor.GetMenuAsync(PlayerId, PlayerMenuAction.AssignScout, Arg.Any<CancellationToken>()).Returns(odd);
        Assert.Contains("lists other durations than expected", Messages(await _editing.ScoutPlayerAsync(PlayerId, null, ScoutingDuration.OneWeek, apply: false)));

        var locked = ScoutMenu();
        locked[1].Children[0].Children[1].CanRun = false;
        _editor.GetMenuAsync(PlayerId, PlayerMenuAction.AssignScout, Arg.Any<CancellationToken>()).Returns(locked);
        Assert.Contains("won't take 'OneWeek'", Messages(await _editing.ScoutPlayerAsync(PlayerId, "Ana", ScoutingDuration.OneWeek, apply: false)));
    }

    [Fact]
    public async Task A_warning_from_the_game_allows_a_dry_run_but_stops_an_apply()
    {
        GivePlayer();
        _editor.GetMenuAsync(PlayerId, PlayerMenuAction.AssignScout, Arg.Any<CancellationToken>()).Returns(ScoutMenu("Over budget", warning: true));

        var dry = (await _editing.ScoutPlayerAsync(PlayerId, null, ScoutingDuration.OneWeek, apply: false)).Value;
        var applied = await _editing.ScoutPlayerAsync(PlayerId, null, ScoutingDuration.OneWeek, apply: true);

        Assert.True(dry.ConfirmationIsWarning);
        Assert.Contains("The game warns against this, so it wasn't done: Over budget", Messages(applied));
        await _editor.DidNotReceiveWithAnyArgs().RunMenuEntryAsync(default, default, default!);
    }

    [Fact]
    public async Task A_player_the_game_offers_no_menu_for_is_refused_with_the_reason()
    {
        GivePlayer("Craque", shortlisted: true);
        _editor.GetMenuAsync(PlayerId, PlayerMenuAction.AddToShortlist, Arg.Any<CancellationToken>()).Returns((List<MenuEntry>?)null);
        Assert.Contains("Craque is already on the shortlist", Messages(await _editing.ShortlistPlayerAsync(PlayerId, null, ShortlistDuration.Indefinitely, apply: true)));

        _editor.GetMenuAsync(PlayerId, PlayerMenuAction.RemoveFromShortlist, Arg.Any<CancellationToken>()).Returns((List<MenuEntry>?)null);
        GivePlayer("Craque", shortlisted: false);
        Assert.Contains("Craque isn't on the shortlist", Messages(await _editing.UnshortlistPlayerAsync(PlayerId, apply: true)));

        _editor.GetMenuAsync(PlayerId, PlayerMenuAction.AssignScout, Arg.Any<CancellationToken>()).Returns((List<MenuEntry>?)null);
        Assert.Contains("doesn't offer that for Craque right now", Messages(await _editing.ScoutPlayerAsync(PlayerId, null, ScoutingDuration.OneWeek, apply: true)));
    }

    [Fact]
    public async Task Taking_a_player_off_the_shortlist_runs_the_first_entry_and_reports_him_off_it()
    {
        GivePlayer("Craque", shortlisted: true);
        _editor.GetMenuAsync(PlayerId, PlayerMenuAction.RemoveFromShortlist, Arg.Any<CancellationToken>())
            .Returns([new MenuEntry { Label = "Remover", CanRun = true }]);
        _editor.RunMenuEntryAsync(default, default, default!, default).ReturnsForAnyArgs((ScoutedPlayer?)null);

        var change = (await _editing.UnshortlistPlayerAsync(PlayerId, apply: true)).Value;

        Assert.Equal("Remover", change.Choice);
        Assert.False(change.IsShortlisted);
        Assert.Null(change.Budget);
        await _editor.Received(1).RunMenuEntryAsync(PlayerId, PlayerMenuAction.RemoveFromShortlist, Arg.Is<IReadOnlyList<int>>(p => p.SequenceEqual(new[] { 0 })), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_menu_that_cannot_take_him_off_the_shortlist_is_refused()
    {
        GivePlayer("Craque", shortlisted: true);
        _editor.GetMenuAsync(PlayerId, PlayerMenuAction.RemoveFromShortlist, Arg.Any<CancellationToken>())
            .Returns([new MenuEntry { Label = "Remover", CanRun = false }]);

        Assert.Contains("no entry to take him off the shortlist", Messages(await _editing.UnshortlistPlayerAsync(PlayerId, apply: true)));
    }

    [Fact]
    public async Task Shortlisting_asks_for_the_lists_then_adds_through_the_menu()
    {
        GivePlayer();
        _scouting.GetShortlistsAsync(Arg.Any<CancellationToken>()).Returns([new Shortlist { Name = "(Predefinida)", IsDefault = true }]);
        _editor.GetMenuAsync(PlayerId, PlayerMenuAction.AddToShortlist, Arg.Any<CancellationToken>()).Returns(
        [
            new MenuEntry
            {
                Label = "Adicionar",
                CanRun = true,
                Children = new[] { "Indefinidamente", "1 mes", "3 meses", "6 meses", "1 ano" }.Select(l => new MenuEntry { Label = l, CanRun = true }).ToList()
            }
        ]);
        _editor.RunMenuEntryAsync(default, default, default!, default).ReturnsForAnyArgs(new ScoutedPlayer { Id = PlayerId, Name = "Craque", IsShortlisted = true });

        var change = (await _editing.ShortlistPlayerAsync(PlayerId, null, ShortlistDuration.SixMonths, apply: true)).Value;

        Assert.Equal("Adicionar > 6 meses", change.Choice);
        Assert.True(change.IsShortlisted);
        Assert.Null(change.Budget);
    }

    [Fact]
    public async Task Shortlisting_with_the_game_down_before_the_lists_are_read_is_unavailable()
    {
        _scouting.GetShortlistsAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new GameUnavailableException("down"));

        Assert.IsType<GameUnavailableError>((await _editing.ShortlistPlayerAsync(PlayerId, null, ShortlistDuration.Indefinitely, apply: false)).Errors.Single());
    }

    [Fact]
    public async Task A_run_the_game_rejects_after_planning_is_reported_as_a_validation_error()
    {
        GivePlayer();
        _editor.GetMenuAsync(PlayerId, PlayerMenuAction.AssignScout, Arg.Any<CancellationToken>()).Returns(ScoutMenu());
        _editor.RunMenuEntryAsync(default, default, default!, default).ThrowsAsyncForAnyArgs(new GameRejectedException("menu closed"));

        Assert.Contains("menu closed", Messages(await _editing.ScoutPlayerAsync(PlayerId, null, ScoutingDuration.OneWeek, apply: true)));
    }

    // ---- shortlist menus the existing tests leave out

    [Fact]
    public void A_menu_without_entries_or_a_locked_single_entry_is_refused()
    {
        Assert.Contains("no entry to shortlist", Messages(ScoutingEditingService.PickShortlist([], [], null, ShortlistDuration.Indefinitely)));
        Assert.Contains("won't shortlist him", Messages(ScoutingEditingService.PickShortlist([new MenuEntry { Label = "x", CanRun = false }], [], null, ShortlistDuration.Indefinitely)));
        Assert.Equal([0], ScoutingEditingService.PickShortlist([new MenuEntry { Label = "x", CanRun = true }], [], null, ShortlistDuration.Indefinitely).Value);
    }

    [Fact]
    public void With_several_shortlists_one_the_game_does_not_offer_is_refused_with_the_ones_it_does()
    {
        var menu = new List<MenuEntry>
        {
            new()
            {
                Label = "Adicionar",
                CanRun = true,
                Children =
                [
                    new MenuEntry { Label = "(Predefinida)", CanRun = true, Children = [new MenuEntry { Label = "Indefinidamente", CanRun = true }] },
                    new MenuEntry { Label = "Laterais", CanRun = true, Children = [new MenuEntry { Label = "Indefinidamente", CanRun = true }] }
                ]
            }
        };

        var result = ScoutingEditingService.PickShortlist(menu, [], "Medios", ShortlistDuration.Indefinitely);

        Assert.Contains("the game offers '(Predefinida)', 'Laterais'", Messages(result));
    }

    private static string Messages(FluentResults.Result<List<int>> result)
    {
        Assert.True(result.IsFailed);
        return string.Join(" | ", result.Errors.OfType<ValidationError>().SelectMany(error => error.ErrorMessages));
    }
}
