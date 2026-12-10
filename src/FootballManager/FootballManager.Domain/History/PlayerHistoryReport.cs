using FootballManager.Domain.Common;

namespace FootballManager.Domain.History;

/// <summary>The past seasons of one or more players, as the game's career screen keeps them.</summary>
public class PlayerHistoryReport
{
    public List<PlayerHistory> Players { get; set; } = [];

    /// <summary>Ids asked for that no list the plugin can reach holds.</summary>
    public List<int> NotFound { get; set; } = [];

    public List<string> Warnings { get; set; } = [];
}

/// <summary>One player's seasons, newest first, with his career totals in the league.</summary>
public class PlayerHistory
{
    public int PlayerId { get; set; }
    public string? Name { get; set; }

    /// <summary>True when the game doesn't let the user see this player's career (it sends no seasons then).</summary>
    public bool Hidden { get; set; }

    /// <summary>How many seasons the player has in all, of which <see cref="Seasons"/> holds the newest.</summary>
    public int SeasonsAvailable { get; set; }

    public List<PlayerSeasonEntry> Seasons { get; set; } = [];

    public PlayerCareerTotals? Career { get; set; }

    /// <summary>The league average rating of the seasons given, each weighted by its appearances; null when none has one.</summary>
    public double? WeightedAverageRating { get; set; }

    /// <summary>"up", "down" or "steady": the newest season with a rating against the weighted rating of the older ones given; null with fewer than two.</summary>
    public string? RatingTrend { get; set; }
}

/// <summary>A season at one club: a player who moved mid-season has an entry for each club.</summary>
public class PlayerSeasonEntry
{
    /// <summary>As the game writes it: "2028", or "26-27" for a season across two calendar years.</summary>
    public string? Year { get; set; }

    public string? Club { get; set; }

    /// <summary>The competition the club played in that season (its division).</summary>
    public string? Division { get; set; }

    /// <summary>How the player came to the club or went, in the game's words: "Empréstimo", "560m R$", "Descon.". Empty for none.</summary>
    public string? Transfer { get; set; }

    /// <summary>
    /// The fee as a number: the game's <c>Fee</c> of the entry, in the raw unit of <see cref="MoneyValue.RawUnit"/> (pounds), with the
    /// game's text beside it (which may carry text before the value, as "Empréstimo - 33m R$"). 0 = no fee paid (a free transfer or a loan without a
    /// fee; the text says which); null when the game's Fee is -1 (no transfer, "Descon.").
    /// </summary>
    public MoneyValue? TransferFee { get; set; }

    /// <summary>The league alone; the other competitions are in <see cref="Competitions"/> when asked for.</summary>
    public PlayerSeasonLine League { get; set; } = new();

    /// <summary>One line per kind of competition the game keeps (league, cup, continental, ...), when asked for.</summary>
    public List<PlayerSeasonLine>? Competitions { get; set; }
}

/// <summary>The numbers of one season in one kind of competition. A figure the game left as "-" or empty is null.</summary>
public class PlayerSeasonLine
{
    /// <summary>The game's name for the kind: "Liga", "Taça", "Continental", "Global (Clube)" (all of them together).</summary>
    public string? Type { get; set; }

    public int? Appearances { get; set; }
    public int? Goals { get; set; }
    public int? Assists { get; set; }
    public double? AverageRating { get; set; }
    public double? PassCompletionPercentage { get; set; }
    public double? TacklesWonPer90 { get; set; }
    public double? DribblesMadePer90 { get; set; }
    public int? PlayerOfTheMatchAwards { get; set; }
    public int? YellowCards { get; set; }
    public int? RedCards { get; set; }
    public int? CleanSheets { get; set; }
    public int? Conceded { get; set; }
}

/// <summary>A player's career in the league, as the game totals it.</summary>
public class PlayerCareerTotals
{
    public int? LeagueAppearances { get; set; }
    public int? LeagueGoals { get; set; }
    public int? LeagueAssists { get; set; }
    public double? LeagueAverageRating { get; set; }
    public int? LeagueCleanSheets { get; set; }
    public int? LeaguePlayerOfTheMatchAwards { get; set; }

    /// <summary>Every competition together.</summary>
    public int? Appearances { get; set; }

    public int? Goals { get; set; }
}
