namespace FootballManager.Domain.Tactics;

/// <summary>A player named for a set-piece role, by the FM id every other tool uses.</summary>
public record SetPiecePlayer(int PlayerId, string Name);

/// <summary>The team's captains. The set-piece takers and who is responsible for them are not read yet (see #38).</summary>
public class SetPieces
{
    public SetPiecePlayer? Captain { get; set; }
    public SetPiecePlayer? ViceCaptain { get; set; }

    /// <summary>What the game didn't send.</summary>
    public List<string> Warnings { get; set; } = [];
}
