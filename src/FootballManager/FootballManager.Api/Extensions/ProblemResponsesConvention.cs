using System.Reflection;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationModels;

namespace FootballManager.Api.Extensions;

/// <summary>
/// Documents, in the OpenAPI doc, the error answers that <see cref="ResultExtensions.ToGetResult{TDomainModel,TResponseModel}"/>
/// really sends: a <see cref="ProblemDetails"/> body for 400, 404, 409 (a write's plan token no longer matches), 422 (the game is up but has no such item, or didn't understand the query), 500 and 503. The actions' return type only names
/// <c>ProblemHttpResult</c>, which carries no status of its own, so without this the doc would list no error responses at all.
/// 403 (<c>RequireMcpClientForWrites</c>) and 415 are answered by middleware and the framework, not by these actions,
/// so they are intentionally left out.
/// </summary>
public sealed class ProblemResponsesConvention : IActionModelConvention
{
    public const string ProblemContentType = "application/problem+json";

    public static readonly int[] Statuses =
    [
        StatusCodes.Status400BadRequest,
        StatusCodes.Status404NotFound,
        StatusCodes.Status409Conflict,
        StatusCodes.Status422UnprocessableEntity,
        StatusCodes.Status500InternalServerError,
        StatusCodes.Status503ServiceUnavailable
    ];

    public void Apply(ActionModel action)
    {
        if (!ReturnsProblem(action.ActionMethod))
        {
            return;
        }

        foreach (var status in Statuses)
        {
            action.Filters.Add(new ProducesResponseTypeAttribute(typeof(ProblemDetails), status, ProblemContentType));
        }
    }

    private static bool ReturnsProblem(MethodInfo method)
    {
        var returnType = method.ReturnType;
        if (returnType.IsGenericType
            && (returnType.GetGenericTypeDefinition() == typeof(Task<>) || returnType.GetGenericTypeDefinition() == typeof(ValueTask<>)))
        {
            returnType = returnType.GetGenericArguments()[0];
        }

        return returnType.IsGenericType && returnType.GetGenericArguments().Contains(typeof(ProblemHttpResult));
    }
}
