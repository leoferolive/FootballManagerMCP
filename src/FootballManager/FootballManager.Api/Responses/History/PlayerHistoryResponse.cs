using FootballManager.Api.Responses.Common;

namespace FootballManager.Api.Responses.History;

public class PlayerHistoryReportResponse
{
    public List<PlayerHistoryResponse> Players { get; set; } = [];

    /// <summary>What the raw transferFee amounts are (only given with a fee in the answer).</summary>
    public string? RawUnit { get; set; }

    /// <summary>Ids asked for that the plugin can't reach: not in the squad, the scouting lists, a search the user ran or a competition's stats read.</summary>
    public List<int>? NotFound { get; set; }

    public List<string>? Warnings { get; set; }
}

public class PlayerHistoryResponse
{
    public int PlayerId { get; set; }
    public string? Name { get; set; }

    /// <summary>Present (true) when the game doesn't show the user this player's career: no seasons are given.</summary>
    public bool? Hidden { get; set; }

    /// <summary>How many seasons (years) the player has in all, of which seasons holds the newest.</summary>
    public int SeasonsAvailable { get; set; }

    /// <summary>Newest first. A player who moved mid-season has an entry for each club.</summary>
    public List<PlayerSeasonEntryResponse> Seasons { get; set; } = [];

    /// <summary>His career in the league (competitions together for appearances and goals).</summary>
    public PlayerCareerTotalsResponse? Career { get; set; }

    /// <summary>The seasons given: the league average rating, each entry weighted by its appearances.</summary>
    public double? WeightedAverageRating { get; set; }

    /// <summary>"up", "down" or "steady" (0.1 either way): the newest season against the weighted rating of the older ones given.</summary>
    public string? RatingTrend { get; set; }
}

public class PlayerSeasonEntryResponse
{
    /// <summary>"2028", or "26-27" for a season across two calendar years.</summary>
    public string? Year { get; set; }

    public string? Club { get; set; }

    /// <summary>The competition the club played in that season.</summary>
    public string? Division { get; set; }

    /// <summary>The game's text for how the player came or went: a loan, a fee, "Descon." (unknown).</summary>
    public string? Transfer { get; set; }

    /// <summary>The fee as a number: amount (raw, see rawUnit; 0 = no fee paid: a free transfer or a loan without a fee, the text says which) and the game's own text, which may carry text before the value ("Empréstimo - 33m R$"). Absent when the game's fee is -1 (no transfer, "Descon.").</summary>
    public MoneyResponse? TransferFee { get; set; }

    public PlayerSeasonLineResponse League { get; set; } = new();

    /// <summary>Only with leagueOnly=false: a line per kind of competition the game keeps, ending with all of them together.</summary>
    public List<PlayerSeasonLineResponse>? Competitions { get; set; }
}

public class PlayerSeasonLineResponse
{
    /// <summary>The game's name for the kind of competition, in its language.</summary>
    public string? Type { get; set; }

    /// <summary>0 for a season without matches, whose other figures are then left out.</summary>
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

public class PlayerCareerTotalsResponse
{
    public int? LeagueAppearances { get; set; }
    public int? LeagueGoals { get; set; }
    public int? LeagueAssists { get; set; }
    public double? LeagueAverageRating { get; set; }
    public int? LeagueCleanSheets { get; set; }
    public int? LeaguePlayerOfTheMatchAwards { get; set; }
    public int? Appearances { get; set; }
    public int? Goals { get; set; }
}
