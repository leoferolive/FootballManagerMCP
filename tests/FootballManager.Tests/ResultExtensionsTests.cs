using FluentResults;
using FootballManager.Api.Extensions;
using FootballManager.Application.ResultErrors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace FootballManager.Tests;

public class ResultExtensionsTests
{
    [Fact]
    public void A_missing_entity_answers_404_with_the_reason()
    {
        var result = Result.Fail<string>(new EntityDoesNotExistError("No match was played on 1900-01-01.")).ToGetResult(value => value);

        var problem = Assert.IsType<ProblemHttpResult>(result.Result);
        Assert.Equal(StatusCodes.Status404NotFound, problem.StatusCode);
        Assert.Equal("No match was played on 1900-01-01.", problem.ProblemDetails.Detail);
    }
}
