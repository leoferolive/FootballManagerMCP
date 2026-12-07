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
