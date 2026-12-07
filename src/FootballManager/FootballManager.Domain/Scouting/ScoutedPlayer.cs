using FootballManager.Domain.Common;
using FootballManager.Domain.Players;
using FootballManager.Domain.Tactics;

namespace FootballManager.Domain.Scouting;

/// <summary>
/// A player outside the club as the user's scouts know him: only what the game shows the user, so ranges where
/// knowledge is partial. Text values (positions, verdicts, areas, value and wage) are in the game's display language.
/// </summary>
public class ScoutedPlayer
{
    /// <summary>FM's unique id for the person, stable for the lifetime of the save.</summary>
    public int Id { get; set; }
    public required string Name { get; set; }
    public int? Age { get; set; }
    public string? Club { get; set; }
    public string? Nation { get; set; }

    /// <summary>Positions as FM abbreviates them, e.g. "D (C)" or "M/MO (G)".</summary>
    public string? Positions { get; set; }

    /// <summary>The foot he favours and how well he uses each, as far as the user's scouting knows. Null when the game doesn't tell.</summary>
    public PlayerFoot? Foot { get; set; }

    /// <summary>The position the scouts rate him best in.</summary>
    public TacticalPosition? BestPosition { get; set; }

    /// <summary>The scouts' best role for him with the ball, as the game's English key (e.g. "BallPlayingCentreBack").</summary>
    public string? BestRole { get; set; }

    /// <summary>The scouts' best role for him without the ball, as the game's English key.</summary>
    public string? BestOutOfPossessionRole { get; set; }

    /// <summary>The scouts' grade, 0 ("needs watching") to 12 ("priority"); see <see cref="GradeLabel"/>.</summary>
    public int? Grade { get; set; }

    /// <summary>The grade as the game names it, e.g. "Excellent".</summary>
    public string? GradeLabel { get; set; }

    /// <summary>The scouts' verdict, e.g. "Would be an excellent signing."</summary>
    public string? Recommendation { get; set; }

    /// <summary>The scouts' current ability stars on the game's 0-20 scale (20 is five stars), relative to the user's squad.</summary>
    public Rating? AbilityStars { get; set; }

    /// <summary>The scouts' potential ability stars on the same scale.</summary>
    public Rating? PotentialStars { get; set; }

    /// <summary>How well the scouts know him, out of <see cref="KnowledgeMax"/>; ranges narrow as it grows.</summary>
    public int? KnowledgeLevel { get; set; }
    public int? KnowledgeMax { get; set; }

    /// <summary>The knowledge level as the game names it.</summary>
    public string? Knowledge { get; set; }

    /// <summary>The scouts' estimate of his transfer value, e.g. "7,76M € - 9,21M €".</summary>
    public string? Value { get; set; }

    /// <summary>The scouts' estimate of his wage demands.</summary>
    public string? Wage { get; set; }

    /// <summary>
    /// The low end of the scouts' wage-demand range as a raw number (pounds sterling per week, the unit of
    /// <see cref="MoneyValue.RawUnit"/>), with the game's text; what he would ask the user's club, not what he is paid now. Null when unknown.
    /// </summary>
    public MoneyValue? MinWage { get; set; }

    /// <summary>The high end of the same range; equal to <see cref="MinWage"/> once he is fully scouted.</summary>
    public MoneyValue? MaxWage { get; set; }

    /// <summary>His contract with his club (the wage it pays, the whole contract's wage, end, value). Only filled when asked for.</summary>
    public PlayerContract? Contract { get; set; }

    /// <summary>True when the wage his club pays was pending or rejected by the game: a missing one is then unknown, not N/D.</summary>
    public bool ClubWageUnanswered { get; set; }

    public string? StrongestArea { get; set; }
    public string? WeakestArea { get; set; }
    public bool IsShortlisted { get; set; }
    public bool IsBeingScouted { get; set; }
    public int? DaysSinceLastScouted { get; set; }

    /// <summary>The statuses the game shows for him: a transfer agreed, listed for transfer or loan, injured, ...</summary>
    public List<PlayerStatus> Statuses { get; set; } = [];

    /// <summary>Only filled when asked for; ranges while knowledge is partial.</summary>
    public List<PlayerAttribute> Attributes { get; set; } = [];

    /// <summary>
    /// This season's numbers (usage and the stat groups asked for; see <see cref="Player.StatGroups"/>). They aren't
    /// masked by the user's scouting: the game shows them for any player, so they say nothing about his hidden side.
    /// Null when not asked for or when he has no minutes this season.
    /// </summary>
    public PlayerSeasonDetail? StatGroups { get; set; }

    /// <summary>The latest scout report, only filled when asked for.</summary>
    public ScoutReport? Report { get; set; }

    /// <summary>Hidden. Only requested when the user agreed to see hidden data; null when the game masks it.</summary>
    public int? CurrentAbility { get; set; }

    /// <summary>Hidden. Only requested when the user agreed to see hidden data; null when the game masks it.</summary>
    public int? PotentialAbility { get; set; }

    public bool HasHiddenValues => CurrentAbility is not null
        || PotentialAbility is not null
        || Attributes.Any(a => a.Category == AttributeCategory.Hidden && a.IsKnown);
}
