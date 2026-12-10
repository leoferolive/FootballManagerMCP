namespace FootballManager.Api.Mappings;

/// <summary>What a live match answer says about itself, so a reader doesn't guess at what the game doesn't give.</summary>
public static class LiveMatchNotes
{
    public const string Stats =
        "The game keeps no team totals while a match is live: each team's numbers are sums of its players' (those who left the "
        + "pitch included), so shots, xG, passes, fouls and the rest are right, but possession isn't available.";

    public static readonly string[] Unavailable =
    [
        "possession (the game's team possession doesn't move live; no source found)",
        "the events timeline and commentary",
        "the minute of a goal or a card (goals, assists and cards are only counted per player)",
        "whether the match is paused (the clock moving between two reads is the only sign)",
        "who a substitute replaced, and when the tactic was changed during the match (only what it is now is given, in tactic)",
        "player instructions of the tactic in use (tactic has the team instructions, formation and roles)",
        "team talk and touchline shouts (nothing was ever seen in the game's record of them)"
    ];
}
