namespace FootballManager.Application.Exceptions;

/// <summary>The game can't tell where one player's league is (he is gone from the list that held him, his club has no division); the message says why.</summary>
public class PlayerNotLocatedException(string message, Exception? innerException = null) : Exception(message, innerException);
