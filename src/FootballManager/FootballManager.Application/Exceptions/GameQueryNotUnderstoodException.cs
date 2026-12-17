namespace FootballManager.Application.Exceptions;

/// <summary>
/// The game answered a read with a 400 that is not "no such item": the plugin refused the query itself (a malformed selector, no
/// properties, an unknown record type, a root binding it doesn't have...). The game is up; MCPFM asked something it doesn't
/// understand, so it is an MCPFM bug or a game version MCPFM doesn't know, not a missing item and not an unavailable game. A
/// <see cref="GameUnavailableException"/> on purpose, like <see cref="GameItemNotFoundException"/>, so callers' handling is unchanged.
/// </summary>
public class GameQueryNotUnderstoodException(string message, string selector, Exception? innerException = null)
    : GameUnavailableException(message, innerException)
{
    /// <summary>What the request pointed at: its base selector, list, root or, without one, the endpoint.</summary>
    public string Selector { get; } = selector;
}
