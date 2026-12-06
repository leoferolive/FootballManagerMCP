using FootballManager.Api.Responses.Common;

namespace FootballManager.Api.Extensions;

/// <summary>
/// The opt-in numeric format for ratings and attributes: with <c>numericRatings=true</c> in the query of any API
/// request, exact ratings are written as JSON numbers and ranges as {"min","max"} objects instead of the game's text
/// ("17", "15-17"). Without it (or with any other value) the answer is exactly what it has always been.
/// </summary>
public sealed class NumericRatingsQuery(RequestDelegate next)
{
    public const string ParameterName = "numericRatings";

    public async Task InvokeAsync(HttpContext context)
    {
        var requested = context.Request.Query.TryGetValue(ParameterName, out var values)
                        && values.Any(v => string.Equals(v, "true", StringComparison.OrdinalIgnoreCase));

        using (RatingFormat.Use(requested))
        {
            await next(context);
        }
    }
}
