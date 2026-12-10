namespace FootballManager.Domain.Promises;

/// <summary>
/// The promises the user's manager has made, as the game's promises screen holds them, and the concerns players have
/// (the reasons the game gives for their unhappiness). Reads only.
/// </summary>
public class PromiseReport
{
    public List<Promise> Promises { get; set; } = [];

    /// <summary>Whether the concerns were read: false when not asked for or when the squad read failed.</summary>
    public bool ConcernsRead { get; set; }

    /// <summary>Squad players with a reason the game lists, or an area the game rates above neutral, in the squad's order.</summary>
    public List<PlayerConcerns> Concerns { get; set; } = [];

    /// <summary>What to tell the user about what is missing or uncertain.</summary>
    public List<string> Warnings { get; set; } = [];
}

public class Promise
{
    /// <summary>Who the promise was made to: a player of the squad, or another person (a manager lending a player, the board).</summary>
    public PromiseRecipient Recipient { get; set; } = new();

    /// <summary>The promise's title in the game's language (e.g. "Vender jogador").</summary>
    public string? Title { get; set; }

    public string? Description { get; set; }

    /// <summary>yyyy-MM-dd.</summary>
    public string? StartDate { get; set; }

    /// <summary>The deadline, yyyy-MM-dd.</summary>
    public string? EndDate { get; set; }

    public int? DaysRemaining { get; set; }

    /// <summary>How much of the promise's period has passed, 0 to 100.</summary>
    public double? TimePassedPercent { get; set; }

    /// <summary>The game's text for the time left (e.g. "10 dias"), in its language.</summary>
    public string? TimeLeft { get; set; }

    /// <summary>
    /// The game's own sentence about how the player feels about the promise so far, in its language: the one reliable
    /// reading of whether it is being kept.
    /// </summary>
    public string? Status { get; set; }

    /// <summary>The game's progress flag and status icon, raw: the meaning of their values isn't confirmed, read the status text.</summary>
    public int? ProgressFlag { get; set; }

    public int? StatusIcon { get; set; }

    /// <summary>False for a promise the game lists as completed (only with includeCompleted).</summary>
    public bool Active { get; set; } = true;

    /// <summary>The measurable goal a promise can carry (e.g. appearances), when it has one.</summary>
    public PromiseTarget? Target { get; set; }
}

public class PromiseRecipient
{
    public int? Id { get; set; }

    public string? Name { get; set; }

    public bool IsPlayer { get; set; }
}

public class PromiseTarget
{
    public string? Title { get; set; }

    /// <summary>The game's text for progress (e.g. "3 / 10"), in its language.</summary>
    public string? Progress { get; set; }

    public double? Current { get; set; }

    public double? Goal { get; set; }
}

public class PlayerConcerns
{
    public int? Id { get; set; }

    public string? Name { get; set; }

    /// <summary>The game's own list of what the player is unhappy about, in its language, most tagged by the game such as "(Pediu para sair)".</summary>
    public List<string> Reasons { get; set; } = [];

    /// <summary>The areas the game doesn't rate neutral (0), in either direction (playing time, club, management, treatment): read the description, a non-zero level can be a happy one.</summary>
    public List<HappinessArea> Areas { get; set; } = [];
}

public class HappinessArea
{
    /// <summary>playingTime, club, management or treatment.</summary>
    public string Area { get; set; } = string.Empty;

    /// <summary>The game's raw level; 0 is neutral. Its other values' meaning isn't confirmed (seen: 1 worried, 2 supporting a team-mate, 5 asked to leave, -2 dissatisfied, -3 to -5 content to radiant): read the description.</summary>
    public int Severity { get; set; }

    /// <summary>The game's sentence, in its language, without its markup.</summary>
    public string? Description { get; set; }
}
