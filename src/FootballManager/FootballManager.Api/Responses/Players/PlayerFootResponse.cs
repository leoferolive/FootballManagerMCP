using FootballManager.Domain.Players;

namespace FootballManager.Api.Responses.Players;

public class PlayerFootResponse
{
    /// <summary>
    /// LeftOnly, Left, RightOnly, Right or Either, whatever the game's language; left out when the game gives none.
    /// </summary>
    public PreferredFoot? Preferred { get; set; }

    /// <summary>The game's name for it, in its display language.</summary>
    public string? Label { get; set; }

    /// <summary>How well he uses each foot, 1-20; left out when the game doesn't tell.</summary>
    public int? Left { get; set; }
    public int? Right { get; set; }
}
