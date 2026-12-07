namespace FootballManager.Infrastructure.Dtos.Competitions;

/// <summary>A transfer status's text, in the game's display language, and the note the game shows under it.</summary>
internal sealed class BridgeTransferStatusTextDto
{
    public string? Text { get; set; }
    public string? Hint { get; set; }
}
