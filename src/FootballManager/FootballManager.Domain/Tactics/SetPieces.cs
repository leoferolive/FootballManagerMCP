namespace FootballManager.Domain.Tactics;

/// <summary>A player named for a set-piece role, by the FM id every other tool uses.</summary>
public record SetPiecePlayer(int PlayerId, string Name);

/// <summary>
/// A person the game names for a set-piece role. <see cref="GameIndex"/> is the game's database index of the person, always
/// there; <see cref="Id"/> (the FM id every other tool uses) and <see cref="Name"/> only when the person could be matched to
/// the first-team squad or the user's manager.
/// </summary>
public record SetPiecePerson(int GameIndex, int? Id = null, string? Name = null);

/// <summary>Who decides one kind of set-piece work, and whether that is the user's manager.</summary>
public class SetPieceResponsible
{
    public bool? ManagerControls { get; set; }
    public SetPiecePerson? Person { get; set; }
}

/// <summary>Who is responsible for the set-piece takers, personnel and tactic.</summary>
public class SetPieceResponsibility
{
    public SetPieceResponsible? Takers { get; set; }
    public SetPieceResponsible? Personnel { get; set; }
    public SetPieceResponsible? Tactic { get; set; }
}

/// <summary>The takers of one set piece by foot: the left-footed and the right-footed list, in the game's order (first is the main taker).</summary>
public class SetPieceTakerSides
{
    public List<SetPiecePerson> LeftFoot { get; set; } = [];
    public List<SetPiecePerson> RightFoot { get; set; } = [];
}

/// <summary>Takers by kind of set piece. The game keeps one throw-in list for all three thirds of the pitch.</summary>
public class SetPieceTakers
{
    public SetPieceTakerSides? Corners { get; set; }
    public SetPieceTakerSides? FreeKickDirect { get; set; }
    public SetPieceTakerSides? FreeKickWide { get; set; }
    public SetPieceTakerSides? FreeKickLong { get; set; }
    public SetPieceTakerSides? ThrowIns { get; set; }
}

/// <summary>The team's captains, who is responsible for set pieces and the takers (#38).</summary>
public class SetPieces
{
    public SetPiecePlayer? Captain { get; set; }
    public SetPiecePlayer? ViceCaptain { get; set; }
    public SetPieceResponsibility? Responsibility { get; set; }
    public List<SetPiecePerson>? PenaltyTakers { get; set; }
    public SetPieceTakers? Takers { get; set; }

    /// <summary>The attacking routines of each kind, with their spots; only when asked for.</summary>
    public List<SetPieceRoutines>? Routines { get; set; }

    /// <summary>What the game didn't send.</summary>
    public List<string> Warnings { get; set; } = [];
}
