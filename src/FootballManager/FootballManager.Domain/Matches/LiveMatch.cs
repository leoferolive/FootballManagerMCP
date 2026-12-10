namespace FootballManager.Domain.Matches;

/// <summary>The match the user is playing now, read from the match screen. Nothing but <see cref="InMatch"/> and <see cref="Message"/> when there is none.</summary>
public class LiveMatch
{
    public bool InMatch { get; set; }

    /// <summary>Says why there is nothing to read, when there isn't.</summary>
    public string? Message { get; set; }

    /// <summary>The game's period: FirstHalf, HalfTime, SecondHalf...</summary>
    public string? Period { get; set; }

    /// <summary>The match clock as the game writes it, mm:ss.</summary>
    public string? Clock { get; set; }

    /// <summary>The whole minutes of the clock.</summary>
    public int? Minute { get; set; }

    /// <summary>The added time the game has announced, in minutes; null when none has.</summary>
    public int? AddedTimeMinutes { get; set; }

    public int? HomeGoals { get; set; }
    public int? AwayGoals { get; set; }

    public Venue? HumanSide { get; set; }
    public string? Opponent { get; set; }
    public string? Competition { get; set; }
    public string? Stadium { get; set; }
    public int? Attendance { get; set; }
    public string? Kickoff { get; set; }
    public string? Weather { get; set; }

    /// <summary>The competition's substitution rules, as the game words them.</summary>
    public string? SubstitutionRules { get; set; }

    /// <summary>The tactic the user's team plays now, which the saved one (get_tactics) is not; null when it couldn't be read.</summary>
    public LiveMatchTactic? Tactic { get; set; }

    public LiveMatchTeam? Home { get; set; }
    public LiveMatchTeam? Away { get; set; }

    public List<string> Warnings { get; set; } = [];
}
