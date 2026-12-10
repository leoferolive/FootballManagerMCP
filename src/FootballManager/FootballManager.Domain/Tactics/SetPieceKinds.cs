namespace FootballManager.Domain.Tactics;

/// <summary>
/// The kinds of set piece by the keys the tools use, and the game's own numbers for each: the type its dropdown (and the
/// reads of its taker lists and routines) are given, and for a throw-in the third of the pitch it is taken in.
/// </summary>
public static class SetPieceKinds
{
    public const string Corners = "corners";
    public const string FreeKickDirect = "freeKickDirect";
    public const string FreeKickWide = "freeKickWide";
    public const string FreeKickLong = "freeKickLong";

    /// <summary>The takers of all three thirds' throw-ins: the game keeps one list for them.</summary>
    public const string ThrowIns = "throwIns";

    public const string ThrowInDefensive = "throwInDefensive";
    public const string ThrowInMiddle = "throwInMiddle";
    public const string ThrowInAttacking = "throwInAttacking";

    /// <summary>Kinds that have takers.</summary>
    public static readonly IReadOnlyList<string> WithTakers = [Corners, FreeKickDirect, FreeKickWide, FreeKickLong, ThrowIns];

    /// <summary>Kinds that have routines: throw-ins have one set for each third of the pitch.</summary>
    public static readonly IReadOnlyList<string> WithRoutines =
        [Corners, FreeKickDirect, FreeKickWide, FreeKickLong, ThrowInDefensive, ThrowInMiddle, ThrowInAttacking];

    /// <summary>The game's set-piece type for the kind, or null for a key that isn't one.</summary>
    public static int? TypeOf(string kind)
    {
        return kind switch
        {
            Corners => 0,
            FreeKickDirect => 1,
            FreeKickWide => 3,
            FreeKickLong => 4,
            ThrowIns => 2,
            ThrowInDefensive => 6,
            ThrowInMiddle => 5,
            ThrowInAttacking => 2,
            _ => null
        };
    }
}
