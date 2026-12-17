using FluentResults;
using FootballManager.Application.Exceptions;

namespace FootballManager.Application.ResultErrors;

public class GameUnavailableError(string message) : Error(message)
{
    /// <summary>The error for a failed read: a game that has no such item stays apart from one that didn't answer.</summary>
    public static GameUnavailableError From(GameUnavailableException exception) => exception switch
    {
        GameItemNotFoundException missing => new GameItemNotFoundError(missing.Message, missing.Selector),
        GameQueryNotUnderstoodException refused => new GameQueryNotUnderstoodError(refused.Message, refused.Selector),
        _ => new GameUnavailableError(exception.Message)
    };
}
