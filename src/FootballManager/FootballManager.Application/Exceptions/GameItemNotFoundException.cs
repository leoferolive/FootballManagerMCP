namespace FootballManager.Application.Exceptions;

/// <summary>
/// The game answered a read with a 400: it is running and answering, but doesn't have the item or path the request named
/// (e.g. "No item of '...' has UniqueId 'N'", a root such as 'Match' that isn't open). The API tells it apart from a game that is
/// closed or busy (<see cref="GameUnavailableException"/>, 503): asking again won't help, the request points at something that
/// isn't there. It is a <see cref="GameUnavailableException"/> on purpose, so every caller that already treats a failed read as
/// "no answer" (a write that stops with nothing written, a tolerant list read) behaves as before; only the answer to the user changes.
/// A write the game refuses is a <see cref="GameRejectedException"/>, never this.
/// </summary>
public class GameItemNotFoundException(string message, string selector, Exception? innerException = null)
    : GameUnavailableException(message, innerException)
{
    /// <summary>What the request pointed at: its base selector (the path of the record) or, without one, the endpoint.</summary>
    public string Selector { get; } = selector;
}
