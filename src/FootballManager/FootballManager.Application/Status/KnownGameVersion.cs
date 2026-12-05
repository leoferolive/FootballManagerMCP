namespace FootballManager.Application.Status;

/// <summary>A game build MCPFM has been tried on, and what was verified there.</summary>
public record KnownGameVersion(string Version, bool ReadsTested, bool WritesTested, string Note);
