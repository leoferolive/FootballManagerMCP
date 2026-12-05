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

    /// <summary>Every group a player can play, in the game's order of positions (defence first); empty when his positions weren't read.</summary>
    public static List<PositionGroup> Of(Player player)
    {
        return (player.PositionCodes ?? []).Select(Of).Distinct().ToList();
    }

    /// <summary>
    /// The group the player is compared in by default: the first of his groups. The game gives the positions a player can
    /// play, not the one he's played most, so a player listed "AM (C), ST" counts as an AM; ask for another group to override.
    /// </summary>
    public static PositionGroup? Primary(Player player)
    {
        var groups = Of(player);
        return groups.Count == 0 ? null : groups[0];
    }
}
