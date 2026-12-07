using System.ComponentModel;

namespace McpServer.Tools;

[Description("A player's own training to change. Anything left out stays as it is.")]
public sealed class PlayerTrainingArgument
{
    [Description("The player's FM id, as get_training lists him.")]
    public int PlayerId { get; set; }

    [Description("An additional focus's id from get_training's focusOptions, or -1 for none. Goalkeepers and outfield " +
                 "players have their own; injured players also have rehabilitation.")]
    public long? Focus { get; set; }

    [Description("The position he trains in: an FM code from get_training's positionOptions (includePositionOptions=true), " +
                 "e.g. \"DR\", or \"match\" for the position and role he plays in matches. Any other position needs a role, " +
                 "which \"match\" doesn't take.")]
    public string? Position { get; set; }

    [Description("The in-possession role he trains for: a key from positionOptions' roles, e.g. \"InvertedFullBack\", " +
                 "in position (or his current training position).")]
    public string? Role { get; set; }

    [Description("An out-of-possession role's id from get_training's outOfPossessionRoleOptions (the role he trains for " +
                 "without the ball), or 50 for none. Goalkeepers and outfield players have their own; it's checked against what his dropdown offers now " +
                 "(the same whatever position he trains in), and ids rather than keys name it as the game has no names for them.")]
    public long? OutOfPossessionRole { get; set; }

    [Description("An id from get_training's intensityOptions: -1 automatic (the game picks), 0 half, 1 normal, 2 double, " +
                 "or a rest period (no pitch or gym work for some days).")]
    public long? Intensity { get; set; }
}
