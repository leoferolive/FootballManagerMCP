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
    /// A key that doesn't change with the display language: "first" for the user's team, "youth1" and "youth2" for the game's highest and
    /// second-highest youth team, "reserves" for its reserves, "team&lt;id&gt;" for any other. It doesn't say the age group: the name does.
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
