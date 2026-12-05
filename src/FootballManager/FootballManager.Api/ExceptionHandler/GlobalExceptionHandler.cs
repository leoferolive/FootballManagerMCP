using System.Diagnostics;
using System.Text.Json;
using FootballManager.Api.Resources;
using FootballManager.Application.Exceptions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace FootballManager.Api.ExceptionHandler;

public sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is GameIncompatibleException incompatible)
        {
            logger.LogWarning("Change refused, the game's ids don't match MCPFM's: {Message}", incompatible.Message);
            httpContext.Response.StatusCode = StatusCodes.Status422UnprocessableEntity;

            await httpContext.Response.WriteAsJsonAsync(
                new ProblemDetails
                {
                    Status = StatusCodes.Status422UnprocessableEntity,
                    Title = "The game is not compatible with this change.",
                    Detail = incompatible.Message
                },
                (JsonSerializerOptions?)null, "application/problem+json", cancellationToken);

            return true;
        }

        logger.LogError(exception, "Unhandled exception for {Method} {Path}", httpContext.Request.Method, httpContext.Request.Path);
        var problemDetails = new ProblemDetails
        {
            Status = StatusCodes.Status500InternalServerError,
            Title = ResponseMessages.Status500Title,
            Type = ResponseMessages.Status500Type
        };

        // The one thing worth looking up in the API log; the MCP server passes it on in its 500 message.
        problemDetails.Extensions["traceId"] = Activity.Current?.Id ?? httpContext.TraceIdentifier;

        httpContext.Response.StatusCode = problemDetails.Status.Value;

        await httpContext.Response.WriteAsJsonAsync(
            problemDetails, (JsonSerializerOptions?)null, "application/problem+json", cancellationToken);

        return true;
    }
}
