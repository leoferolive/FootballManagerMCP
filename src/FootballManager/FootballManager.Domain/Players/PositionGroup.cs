using FootballManager.Domain.Tactics;

namespace FootballManager.Domain.Players;

/// <summary>The families of positions players are compared in: peers play the same job, whatever the side of the pitch.</summary>
public enum PositionGroup
{
    /// <summary>Goalkeeper.</summary>
    GK,

    /// <summary>Centre-back (and sweeper).</summary>
    CB,

    /// <summary>Full-back and wing-back, either side.</summary>
    FB,

    /// <summary>Defensive midfielder.</summary>
    DM,

    /// <summary>Central midfielder.</summary>
    CM,

    /// <summary>Attacking midfielder, centrally.</summary>
    AM,

    /// <summary>Wide midfielder or winger, either side.</summary>
    W,

    /// <summary>Striker.</summary>
    ST
}

public static class PositionGroups
{
    public static PositionGroup Of(PitchPosition position)
    {
        return position switch
        {
            PitchPosition.GK => PositionGroup.GK,
            PitchPosition.SW or PitchPosition.DC => PositionGroup.CB,
            PitchPosition.DR or PitchPosition.DL or PitchPosition.WBR or PitchPosition.WBL => PositionGroup.FB,
            PitchPosition.DM => PositionGroup.DM,
            PitchPosition.MC => PositionGroup.CM,
            PitchPosition.MR or PitchPosition.ML or PitchPosition.AMR or PitchPosition.AML => PositionGroup.W,
            PitchPosition.AMC => PositionGroup.AM,
            _ => PositionGroup.ST
        };
    }

    /// <summary>Every group a player can play; empty when his positions weren't read.</summary>
    public static List<PositionGroup> Of(Player player)
    {
        return (player.PositionCodes ?? []).Select(Of).Distinct().ToList();
    }

    // Central jobs before wide ones, and the more defensive of two central ones: a "D (RC)" is a CB, not a full-back; an
    // "AM (RLC)" an AM, not a winger; "DM, M (C)" a DM. The game's positions come in the pitch's bit order (defence
    // first), which says nothing about which one he plays, so the order is this rule's, not the list's.
    private static readonly PositionGroup[] DefaultOrder =
        [PositionGroup.GK, PositionGroup.CB, PositionGroup.DM, PositionGroup.CM, PositionGroup.AM, PositionGroup.ST, PositionGroup.FB, PositionGroup.W];

    /// <summary>
    /// The group the player is compared in when none is asked for: of the groups he can play, the first in the order
    /// above. The game gives the positions a player can play, not the one he's played most (no natural position is read
    /// yet), so ask for another group when this one is wrong.
    /// </summary>
    public static PositionGroup? Default(Player player)
    {
        var groups = Of(player);
        return DefaultOrder.Cast<PositionGroup?>().FirstOrDefault(group => groups.Contains(group!.Value));
    }
}
