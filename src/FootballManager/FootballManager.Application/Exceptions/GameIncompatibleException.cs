namespace FootballManager.Application.Exceptions;

/// <summary>
/// A change was refused before anything was sent because the game no longer has a name an id of it depends on (a game
/// patch renamed or removed it), so the id MCPFM holds can't be trusted. Not a <see cref="GameRejectedException"/>: the
/// services turn those into notes or validation errors, and this one is answered as 422 by the API.
/// </summary>
public class GameIncompatibleException(string message) : Exception(message);
