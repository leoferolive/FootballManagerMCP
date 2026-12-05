namespace FootballManager.Domain.Scouting;

/// <summary>One step of a plan over players: the player, and what would be done to him through his menu.</summary>
public readonly record struct PlannedPlayer(int PlayerId, PlayerMenuAction Action);
