namespace FootballManager.Application.ResultErrors;

/// <summary>
/// The game refused the query itself (see GameQueryNotUnderstoodException). A <see cref="GameUnavailableError"/> for whoever only asks
/// whether the read failed; the API answers it with 422, not the 503 of a game that isn't there.
/// </summary>
public class GameQueryNotUnderstoodError(string message, string selector) : GameUnavailableError(message)
{
    public string Selector { get; } = selector;
}
