using System.Reflection;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationModels;

namespace FootballManager.Api.Extensions;

/// <summary>
/// Documents, in the OpenAPI doc, the error answers that <see cref="ResultExtensions.ToGetResult{TDomainModel,TResponseModel}"/>
/// really sends: a <see cref="ProblemDetails"/> body for 400, 404, 500 and 503. The actions' return type only names
/// <c>ProblemHttpResult</c>, which carries no status of its own, so without this the doc would show empty responses.
/// </summary>
public sealed class ProblemResponsesConvention : IActionModelConvention
{
    public const string ProblemContentType = "application/problem+json";

    public static readonly int[] Statuses =
    [
        StatusCodes.Status400BadRequest,
        StatusCodes.Status404NotFound,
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
        if (returnType.IsGenericType && returnType.GetGenericTypeDefinition() == typeof(Task<>))
        {
            returnType = returnType.GetGenericArguments()[0];
        }

        return returnType.IsGenericType && returnType.GetGenericArguments().Contains(typeof(ProblemHttpResult));
    }
}
