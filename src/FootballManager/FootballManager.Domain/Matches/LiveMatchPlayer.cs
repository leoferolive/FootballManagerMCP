using FootballManager.Domain.Tactics;

namespace FootballManager.Domain.Matches;

/// <summary>One of a team's 23 match-day players, with what the game says of him so far.</summary>
public class LiveMatchPlayer
{
    public required string Name { get; set; }
    public int SquadNumber { get; set; }
    public LivePlayerStatus Status { get; set; }

    /// <summary>The slot he holds (or last held), from his match numbers' position mask; null on the bench.</summary>
    public TacticalPosition? Position { get; set; }

    /// <summary>
    /// Where <see cref="Position"/> comes from when it isn't the game's own mask: <see cref="PositionSources.LastSeen"/> (#143: where an earlier read saw him on the pitch), <see cref="PositionSources.SlotOfSubstitute"/> (deduced,
    /// #142; the fallback for a player never seen) or <see cref="PositionSources.Uncertain"/> (none, and it could not be deduced). Null when the game sent it.
    /// </summary>
    public string? PositionFrom { get; set; }

    /// <summary>The match minute he was last seen on the pitch in <see cref="Position"/>; only with <see cref="PositionSources.LastSeen"/>.</summary>
    public int? PositionSeenMinute { get; set; }

    /// <summary>The lineup slot he holds right now (the game's team selection index); null off the pitch. Not part of the response.</summary>
    public int? Slot { get; set; }

    public bool IsCaptain { get; set; }

    /// <summary>0-100, falling as the match goes on.</summary>
    public int? Condition { get; set; }

    public int? Sharpness { get; set; }

    /// <summary>The match rating so far; null until he has played.</summary>
    public double? Rating { get; set; }

    public int Goals { get; set; }
    public int Assists { get; set; }
    public bool YellowCard { get; set; }
    public bool RedCard { get; set; }

    /// <summary>When a substitute came on.</summary>
    public int? MinuteOn { get; set; }

    /// <summary>When he left the pitch, substituted or injured.</summary>
    public int? MinuteOff { get; set; }

    /// <summary>Null for a substitute still on the bench.</summary>
    public LiveMatchStats? Stats { get; set; }
}

/// <summary>The values of <see cref="LiveMatchPlayer.PositionFrom"/>.</summary>
public static class PositionSources
{
    /// <summary>
    /// A player of the user's side who left comes without a position (the game zeroes it): this is the one an earlier read saw him in
    /// on the pitch (in possession), at <see cref="LiveMatchPlayer.PositionSeenMinute"/>. Not the game's own, and unknown for a player
    /// who left before the MCPFM server first read the match.
    /// </summary>
    public const string LastSeen = "lastSeen";

    /// <summary>
    /// A substituted-off player of the user's side comes without a position (the game zeroes it): this is the position the slot he
    /// held has now, from the substitute who came on in his minute. Wrong if that substitute changed position since.
    /// </summary>
    public const string SlotOfSubstitute = "slotOfSubstitute";

    /// <summary>No position, and the slot couldn't be told (several changes in the same minute, or the substitute is gone).</summary>
    public const string Uncertain = "uncertain";
}
