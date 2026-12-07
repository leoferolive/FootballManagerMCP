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
        "substitutions and stoppages remaining (the game shows them only with the tactics panel open)",
        "who a substitute replaced, and tactical changes made during the match (formation, roles, instructions)",
        "team talk and touchline shouts"
    ];
}
