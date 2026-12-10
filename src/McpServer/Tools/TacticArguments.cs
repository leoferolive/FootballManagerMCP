using System.ComponentModel;

namespace McpServer.Tools;

[Description("A value for each phase of play; leave either out to keep it.")]
public sealed class PhaseValues
{
    [Description("With the ball.")]
    public string? InPossession { get; set; }

    [Description("Without the ball.")]
    public string? OutOfPossession { get; set; }
}

[Description("A list for each phase of play; leave either out to keep that phase as it is.")]
public sealed class PhaseLists
{
    [Description("With the ball.")]
    public List<string>? InPossession { get; set; }

    [Description("Without the ball.")]
    public List<string>? OutOfPossession { get; set; }
}

[Description("A player of the starting eleven and where and how they play. Anything left out stays as it is.")]
public sealed class LineupEntry
{
    [Description("The player's FM id, as get_squad and get_tactics list it.")]
    public int PlayerId { get; set; }

    [Description("FM's position codes, English, with L/R for the side of a central line: GK, DR, DCR, DC, DCL, DL, " +
                 "WBR, WBL, DMR, DM, DML, MR, MCR, MC, MCL, ML, AMR, AMCR, AMC, AMCL, AML, STR, ST, STL.")]
    public PhaseValues? Position { get; set; }

    [Description("Role keys, e.g. CentreForward in possession and TrackingCentreForward out of it. get_role_fit lists " +
                 "each position's roles with their keys and who suits them.")]
    public PhaseValues? Role { get; set; }

    [Description("Player instruction keys from get_tactic_options (at most one per group), e.g. ShootMore. A phase's " +
                 "list replaces all of that phase's instructions: an empty list clears them. Some groups are set by the " +
                 "role or position (a defensive midfielder always holds position): those keep their option, and asking " +
                 "for another fails, naming the one the role sets.")]
    public PhaseLists? Instructions { get; set; }
}

[Description("One whole ordered taker list of a kind and foot.")]
public sealed class TakerListArgument
{
    [Description("corners, freeKickDirect, freeKickWide, freeKickLong or throwIns.")]
    public string Kind { get; set; } = string.Empty;

    [Description("left or right: the takers' foot (the game's two lists), not a pitch side.")]
    public string Foot { get; set; } = string.Empty;

    [Description("FM ids, the main taker first. Players not named leave the list.")]
    public List<int> Players { get; set; } = [];
}

[Description("Asks the set-piece coach or assistant to fill taker lists.")]
public sealed class AssistantArgument
{
    [Description("corners, freeKickDirect, freeKickWide, freeKickLong or throwIns.")]
    public string Kind { get; set; } = string.Empty;

    [Description("left, right or both.")]
    public string Feet { get; set; } = string.Empty;
}

[Description("The instruction of one spot of a routine.")]
public sealed class InstructionArgument
{
    [Description("corners, freeKickDirect, freeKickWide, freeKickLong, throwInDefensive, throwInMiddle or throwInAttacking.")]
    public string Kind { get; set; } = string.Empty;

    [Description("The routine's index in get_tactics (0 is the first).")]
    public int Routine { get; set; }

    [Description("The category's type, as get_tactics lists it.")]
    public int Category { get; set; }

    [Description("The spot's slot in the category.")]
    public int Slot { get; set; }

    [Description("The instruction's label among the spot's options, in the game's language.")]
    public string Instruction { get; set; } = string.Empty;
}

[Description("Drags a spot of a routine onto another: it goes to the other's category.")]
public sealed class SpotMoveArgument
{
    public string Kind { get; set; } = string.Empty;
    public int Routine { get; set; }
    public int FromCategory { get; set; }
    public int FromSlot { get; set; }
    public int ToCategory { get; set; }
    public int ToSlot { get; set; }
}
