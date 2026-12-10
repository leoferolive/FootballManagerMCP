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
    /// <summary>What the game didn't send; left out when empty.</summary>
    public List<string>? Warnings { get; set; }
}
