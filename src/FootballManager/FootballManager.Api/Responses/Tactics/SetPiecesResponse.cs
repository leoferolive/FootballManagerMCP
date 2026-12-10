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
    public List<SetPiecePersonResponse> Left { get; set; } = [];
    public List<SetPiecePersonResponse> Right { get; set; } = [];
}

public class SetPieceTakersResponse
{
    public SetPieceTakerSidesResponse? Corners { get; set; }
    public SetPieceTakerSidesResponse? FreeKickDirect { get; set; }
    public SetPieceTakerSidesResponse? FreeKickWide { get; set; }
    public SetPieceTakerSidesResponse? FreeKickLong { get; set; }
    public SetPieceTakerSidesResponse? ThrowIns { get; set; }
}

public class SetPiecesResponse
{
    public SetPiecePlayerResponse? Captain { get; set; }
    public SetPiecePlayerResponse? ViceCaptain { get; set; }
    public SetPieceResponsibilityResponse? Responsibility { get; set; }
    /// <summary>In the game's order, first is the main taker.</summary>
    public List<SetPiecePersonResponse>? PenaltyTakers { get; set; }
    public SetPieceTakersResponse? Takers { get; set; }
    /// <summary>What the game didn't send; left out when empty.</summary>
    public List<string>? Warnings { get; set; }
}
