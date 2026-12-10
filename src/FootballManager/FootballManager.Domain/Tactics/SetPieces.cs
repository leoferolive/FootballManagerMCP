namespace FootballManager.Domain.Tactics;

/// <summary>A player named for a set-piece role, by the FM id every other tool uses.</summary>
public record SetPiecePlayer(int PlayerId, string Name);

/// <summary>
/// Who takes the team's set pieces and who decides it, as the game's set pieces screen shows. Every value is null when the
/// game didn't send it.
/// </summary>
public class SetPieces
{
    public SetPiecePlayer? Captain { get; set; }
    public SetPiecePlayer? ViceCaptain { get; set; }

    /// <summary>True when the user's manager is responsible for the set pieces, false when they are delegated to staff.</summary>
    public bool? ManagerResponsible { get; set; }

    /// <summary>True when the manager picks the takers themselves; false when the person responsible for them does.</summary>
    public bool? ManagerControlsTakers { get; set; }

    /// <summary>The staff member who picks the takers, when the manager doesn't.</summary>
    public string? ResponsiblePerson { get; set; }

    /// <summary>What the game didn't send.</summary>
    public List<string> Warnings { get; set; } = [];
}
