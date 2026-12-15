namespace FootballManager.Domain.Players;

/// <summary>
/// One of the squads of the user's club: its first team, its reserves or one of its youth teams. Each is a team of its own
/// in the game, with an id.
/// </summary>
public class ClubTeam
{
    /// <summary>FM's unique id of the team.</summary>
    public int Id { get; set; }

    /// <summary>
    /// Where the game keeps the team on the club, whatever the display language: "first", "reserves", "youth", "youth3",
    /// "youth4" or "youth5". It says which slot of the club the team is in, not its age group: the age group is in the name.
    /// </summary>
    public required string Key { get; set; }

    /// <summary>The team's name as the game writes it, in the display language (e.g. the age group).</summary>
    public required string Name { get; set; }

    /// <summary>The competition or division the team plays in; null when the game doesn't say (a team that plays none).</summary>
    public string? League { get; set; }

    /// <summary>How many players the team has now; null when the game didn't answer.</summary>
    public int? PlayerCount { get; set; }

    public bool IsFirstTeam { get; set; }
}
