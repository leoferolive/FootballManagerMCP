namespace FootballManager.Api.Responses.Tactics;

public class SetPiecePlayerResponse
{
    /// <summary>The FM id, as get_squad and the other tools give it.</summary>
    public int PlayerId { get; set; }
    public required string Name { get; set; }
}

public class SetPiecePersonResponse
{
    /// <summary>The game's database index of the person; always there.</summary>
    public int GameIndex { get; set; }
    /// <summary>The FM id, as get_squad gives it; left out when the person isn't in the first-team squad (nor the user's manager).</summary>
    public int? Id { get; set; }
    public string? Name { get; set; }
}

public class SetPieceResponsibleResponse
{
    /// <summary>Whether the user's manager decides this; false when it is delegated.</summary>
    public bool? ManagerControls { get; set; }
    public SetPiecePersonResponse? Person { get; set; }
}

public class SetPieceResponsibilityResponse
{
    public SetPieceResponsibleResponse? Takers { get; set; }
    public SetPieceResponsibleResponse? Personnel { get; set; }
    public SetPieceResponsibleResponse? Tactic { get; set; }
}

public class SetPieceTakerSidesResponse
{
    public List<SetPiecePersonResponse> LeftFoot { get; set; } = [];
    public List<SetPiecePersonResponse> RightFoot { get; set; } = [];
}

public class SetPieceTakersResponse
{
    public SetPieceTakerSidesResponse? Corners { get; set; }
    public SetPieceTakerSidesResponse? FreeKickDirect { get; set; }
    public SetPieceTakerSidesResponse? FreeKickWide { get; set; }
    public SetPieceTakerSidesResponse? FreeKickLong { get; set; }
    public SetPieceTakerSidesResponse? ThrowIns { get; set; }
}

public class RoutineOptionResponse
{
    /// <summary>The instruction's label, in the game's language: what set_set_pieces takes as an instruction.</summary>
    public required string Label { get; set; }

    /// <summary>False when the game won't take it for this spot.</summary>
    public bool Enabled { get; set; }
}

public class RoutineSpotResponse
{
    /// <summary>The spot's place in its category: 0 is first and gets the category's best available player.</summary>
    public int Slot { get; set; }

    /// <summary>The spot's name on the routine's pitch (a1, b2...).</summary>
    public string? Name { get; set; }

    /// <summary>Who the game would put there now (it picks by the category's ranking at match time).</summary>
    public SetPiecePersonResponse? Player { get; set; }

    public string? Instruction { get; set; }
    public int? InstructionId { get; set; }
    public List<RoutineOptionResponse> Options { get; set; } = [];
}

public class RoutineCategoryResponse
{
    /// <summary>The category's type number, which set_set_pieces names it by.</summary>
    public int Type { get; set; }

    /// <summary>inTheBox or outOfTheBox.</summary>
    public required string Zone { get; set; }

    public List<RoutineSpotResponse> Spots { get; set; } = [];
}

public class SetPieceRoutineResponse
{
    /// <summary>The routine's place among the kind's, 0 first: what set_set_pieces calls routine.</summary>
    public int Index { get; set; }

    public string? Name { get; set; }
    public int? Effectiveness { get; set; }
    public SetPiecePersonResponse? Taker { get; set; }
    public List<RoutineCategoryResponse> Categories { get; set; } = [];
}

public class SetPieceRoutinesResponse
{
    public required string Kind { get; set; }
    public int Count { get; set; }
    public int? Max { get; set; }
    public List<SetPieceRoutineResponse> Routines { get; set; } = [];
}

public class SetPiecesResponse
{
    public SetPiecePlayerResponse? Captain { get; set; }
    public SetPiecePlayerResponse? ViceCaptain { get; set; }
    public SetPieceResponsibilityResponse? Responsibility { get; set; }
    /// <summary>In the game's order, first is the main taker.</summary>
    public List<SetPiecePersonResponse>? PenaltyTakers { get; set; }
    public SetPieceTakersResponse? Takers { get; set; }
    /// <summary>The attacking routines of each kind, spot by spot; only with includeSetPieceRoutines.</summary>
    public List<SetPieceRoutinesResponse>? Routines { get; set; }
    /// <summary>What the game didn't send; left out when empty.</summary>
    public List<string>? Warnings { get; set; }
}
