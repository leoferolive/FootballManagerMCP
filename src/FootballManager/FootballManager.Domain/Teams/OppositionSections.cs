namespace FootballManager.Domain.Teams;

/// <summary>Optional parts of an opposition report: each one costs more game reads, so they are asked for by name.</summary>
[Flags]
public enum OppositionSections
{
    None = 0,

    /// <summary>The line-up the game expects the team to play, with each player's role and duty in both phases.</summary>
    ExpectedLineup = 1,

    /// <summary>The expected tactical style with its team instructions, and the manager's profile.</summary>
    Tactics = 2,

    /// <summary>The Data Hub's formation analysis: the shapes the team used and faced, with minutes and chances.</summary>
    Formations = 4,

    /// <summary>The team report's goal analysis: how it scores and concedes, and the game's set-piece notes.</summary>
    GoalAnalysis = 8
}
