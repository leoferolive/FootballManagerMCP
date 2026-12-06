using FootballManager.Api.Responses.Common;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace FootballManager.Api.Extensions;

/// <summary>
/// Documents numericRatings in Swagger: the parameter on every operation, and what a <see cref="RatingResponse"/> is on
/// the wire (the converter decides that, so the schema generator can't see it).
/// </summary>
public static class NumericRatingsSwagger
{
    public static void Configure(SwaggerGenOptions options)
    {
        options.MapType<RatingResponse>(() => new OpenApiSchema
        {
            Description = "A rating as the game shows it. By default the game's text: \"12\", or \"11-14\" for a range. " +
                          "With numericRatings=true: the number 12 when exact, {\"min\": 11, \"max\": 14} for a range.",
            OneOf =
            [
                new OpenApiSchema { Type = "string", Example = new Microsoft.OpenApi.Any.OpenApiString("11-14") },
                new OpenApiSchema { Type = "integer" },
                new OpenApiSchema
                {
                    Type = "object",
                    Properties = new Dictionary<string, OpenApiSchema>
                    {
                        ["min"] = new() { Type = "integer" },
                        ["max"] = new() { Type = "integer" },
                    },
                    Required = new HashSet<string> { "min", "max" },
                },
            ],
        });
        options.OperationFilter<NumericRatingsParameter>();
    }

    private sealed class NumericRatingsParameter : IOperationFilter
    {
        public void Apply(OpenApiOperation operation, OperationFilterContext context)
        {
            operation.Parameters ??= [];
            operation.Parameters.Add(new OpenApiParameter
            {
                Name = NumericRatingsQuery.ParameterName,
                In = ParameterLocation.Query,
                Required = false,
                Schema = new OpenApiSchema { Type = "boolean", Default = new Microsoft.OpenApi.Any.OpenApiBoolean(false) },
                Description = "true writes ratings and attributes as numbers (exact) or {min, max} (range) instead of the game's " +
                              "text (\"12\", \"11-14\"); a masked value stays null or absent. Any other value keeps the text.",
            });
        }
    }
}
