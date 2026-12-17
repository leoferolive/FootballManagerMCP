using FluentResults;
using FootballManager.Api.Resources;
using FootballManager.Application.ResultErrors;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace FootballManager.Api.Extensions;

public static class ResultExtensions
{
    public static Results<Ok<TResponseModel>, ProblemHttpResult> ToGetResult<TDomainModel, TResponseModel>(
        this Result<TDomainModel> serviceResult, Func<TDomainModel, TResponseModel> mapper)
    {
        if (serviceResult.IsSuccess)
        {
            return TypedResults.Ok(mapper(serviceResult.Value));
        }

        if (serviceResult.HasError<ValidationError>(out var validationErrors))
        {
            return CreateBadRequestResult(validationErrors);
        }

        // The plan the dry run showed is not what would be written now: the caller must dry-run again.
        if (serviceResult.HasError<PlanChangedError>(out var changed))
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "The plan no longer matches what was shown.",
                detail: changed.First().Message);
        }

        // Say what is missing, so the caller knows what to ask for instead of getting a bare 404.
        if (serviceResult.HasError<EntityDoesNotExistError>(out var missing))
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, detail: missing.First().Message);
        }

        // The game is up and answering, but has no such item: not a 503, asking again won't change it.
        if (serviceResult.HasError<GameItemNotFoundError>(out var notFound))
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity,
                title: ResponseMessages.Status422GameItemTitle,
                detail: $"{notFound.First().Message} The game is running and answering, so this isn't a game-unavailable situation: " +
                        "the request points at something the game doesn't have (an id that isn't listed any more, a screen that isn't open).");
        }

        // The game refused the query itself: an MCPFM bug or a game version it doesn't know, not a missing item nor a 503.
        if (serviceResult.HasError<GameQueryNotUnderstoodError>(out var refused))
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity,
                title: ResponseMessages.Status422QueryTitle,
                detail: $"{refused.First().Message} The game is running and answering, so this isn't a game-unavailable situation: " +
                        "report it (the game may have been updated, or MCPFM sent a malformed query).");
        }

        // The game being closed or busy is expected; say why so the caller can tell the user.
        if (serviceResult.HasError<GameUnavailableError>(out var unavailable))
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: ResponseMessages.Status503Title,
                detail: unavailable.First().Message);
        }

        return TypedResults.Problem(statusCode: StatusCodes.Status500InternalServerError);
    }

    private static ProblemHttpResult CreateBadRequestResult(IEnumerable<ValidationError> validationErrors)
    {
        var errorsDictionary = validationErrors
            .GroupBy(x => x.PropertyName)
            .ToDictionary(
                group => group.Key,
                group => group.SelectMany(x => x.ErrorMessages).ToArray()
            );

        return TypedResults.Problem(new ProblemDetails
        {
            Status = StatusCodes.Status400BadRequest,
            Title = ResponseMessages.Status400Title,
            Extensions = new Dictionary<string, object?> {
                { ResponseMessages.Status400JsonErrorsTitle, errorsDictionary }
            }
        });
    }
}
