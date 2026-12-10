namespace FootballManager.Api.Responses.Tactics;

public class SetPiecePlayerResponse
{
    /// <summary>The FM id, as get_squad and the other tools give it.</summary>
    public int PlayerId { get; set; }
    public required string Name { get; set; }
}

public class SetPiecesResponse
{
    public SetPiecePlayerResponse? Captain { get; set; }
    public SetPiecePlayerResponse? ViceCaptain { get; set; }
    /// <summary>True when the manager is responsible for set pieces, false when they are delegated to staff; left out when the game didn't say.</summary>
    public bool? ManagerResponsible { get; set; }
    /// <summary>True when the manager picks the takers; left out when the game didn't say.</summary>
    public bool? ManagerControlsTakers { get; set; }
    /// <summary>The staff member who picks the takers when the manager doesn't.</summary>
    public string? ResponsiblePerson { get; set; }
    /// <summary>What the game didn't send (e.g. the takers); left out when empty.</summary>
    public List<string>? Warnings { get; set; }
}
