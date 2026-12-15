namespace FootballManager.Domain.Teams;

/// <summary>The game's written finding on one set-piece topic. Topic is the game's graph type; the note is its text.</summary>
public class SetPieceNote
{
    public string Topic { get; set; } = string.Empty;
    public string Note { get; set; } = string.Empty;
}
