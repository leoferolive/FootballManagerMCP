namespace FootballManager.Domain.Transfers;

/// <summary>A club on the other side of a transfer: the game's id and its name as the game shows it.</summary>
public class TransferClub
{
    /// <summary>The game's own id (the club's UniqueId); null when the game didn't send it.</summary>
    public int? Id { get; set; }

    public string? Name { get; set; }
}
