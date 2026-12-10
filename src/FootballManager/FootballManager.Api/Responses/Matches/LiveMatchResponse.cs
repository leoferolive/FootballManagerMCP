namespace FootballManager.Api.Responses.Matches;

/// <summary>
/// The match the user is playing now. With none in progress only <see cref="InMatch"/> (false) and <see cref="Message"/>
/// are sent.
/// </summary>
public class LiveMatchResponse
{
    public bool InMatch { get; set; }

    /// <summary>Says why there is nothing to read, when there isn't.</summary>
    public string? Message { get; set; }

    /// <summary>The game's period: FirstHalf, HalfTime, SecondHalf...</summary>
    public string? Period { get; set; }

    /// <summary>The match clock as the game writes it, mm:ss.</summary>
    public string? Clock { get; set; }

    public int? Minute { get; set; }

    /// <summary>The added time the game has announced, in minutes; left out when none has.</summary>
    public int? AddedTimeMinutes { get; set; }

    public LiveScoreResponse? Score { get; set; }

    /// <summary>Which side the user's team plays: Home or Away.</summary>
    public string? HumanSide { get; set; }

    public string? Opponent { get; set; }
    public string? Competition { get; set; }
    public string? Stadium { get; set; }
    public int? Attendance { get; set; }
    public string? Kickoff { get; set; }

    /// <summary>In the game's display language.</summary>
    public string? Weather { get; set; }

    /// <summary>The competition's substitution rules, as the game words them (in its language).</summary>
    public string? SubstitutionRules { get; set; }

    /// <summary>The tactic the user's team plays now (not the one saved before the match, which get_tactics gives); left out when it couldn't be read.</summary>
    public LiveMatchTacticResponse? Tactic { get; set; }

    public LiveMatchTeamResponse? Home { get; set; }
    public LiveMatchTeamResponse? Away { get; set; }

    /// <summary>How the numbers are made, and that the game keeps no team possession live.</summary>
    public string? StatsNote { get; set; }

    /// <summary>What can't be read while a match is live, so it isn't guessed.</summary>
    public List<string>? Unavailable { get; set; }

    public List<string>? Warnings { get; set; }
}
