using FluentResults;

namespace FootballManager.Application.ResultErrors;

/// <summary>
/// The plan a dry run showed is no longer the one the game would carry out (the planned players differ): nothing was
/// written, and the caller answers 409.
/// </summary>
public class PlanChangedError(string message) : Error(message)
{
    public const string PlayersMessage = "The players the plan covers changed since the dry run (who is planned, what would be done to each, " +
                                         "or who the game now offers the action for). Nothing was sent: run the dry run again and show the user the new plan.";
}
