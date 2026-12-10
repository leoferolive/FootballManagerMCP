using Microsoft.AspNetCore.Http;
using FluentResults;
using FootballManager.Api.Controllers;
using FootballManager.Api.Requests.FunctionScores;
using FootballManager.Application.Services;
using FootballManager.Domain.FunctionScores;
using NSubstitute;

namespace FootballManager.Tests;

// get_function_scores over the API: the query-string forms of the metrics a caller defines and of the percentile columns reach the service.
public class FunctionScoresControllerTests
{
    private readonly IFunctionScoresService _scores = Substitute.For<IFunctionScoresService>();
    private FunctionScoresQuery? _query;

    private async Task<IResult> Get(FunctionScoresRequest request)
    {
        _scores.GetScoresAsync(Arg.Do<FunctionScoresQuery>(q => _query = q), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(new FunctionScoreReport { Pool = "squad", Normalization = "percentile", Table = new PlayerTable() }));

        var result = await new FunctionScoresController(_scores).GetAsync(request);
        return result.Result;
    }

    [Fact]
    public async Task Derived_parts_with_the_same_name_are_gathered_into_one_metric_with_signed_weights()
    {
        await Get(new FunctionScoresRequest
        {
            Profile = ["Flair:1"],
            Derived = ["Flair:chancesCreatedPer90:0.45", "Flair:defending.interceptionsPer90:-0.15", "Net:goalsPer90:1"],
            ColumnPercentiles = true,
            Format = "table"
        });

        Assert.NotNull(_query);
        Assert.True(_query.ColumnPercentiles);
        Assert.Equal(2, _query.Derived!.Count);
        Assert.Equal(0.45, _query.Derived["Flair"]["chancesCreatedPer90"]);
        Assert.Equal(-0.15, _query.Derived["Flair"]["defending.interceptionsPer90"]);
        Assert.Equal(1, _query.Derived["Net"]["goalsPer90"]);
    }

    [Fact]
    public async Task Nothing_defined_is_no_derived_and_a_malformed_or_repeated_part_is_refused_before_the_service()
    {
        await Get(new FunctionScoresRequest { Profile = ["goalsPer90:1"] });
        Assert.Null(_query!.Derived);
        Assert.False(_query.ColumnPercentiles);

        _query = null;
        var bad = await Get(new FunctionScoresRequest { Profile = ["goalsPer90:1"], Derived = ["Flair:chancesCreatedPer90", "x:y:z", "Flair"] });
        Assert.Null(_query);
        Assert.NotNull(bad);

        var twice = await Get(new FunctionScoresRequest { Profile = ["goalsPer90:1"], Derived = ["A:goalsPer90:1", "A:goalsPer90:2"] });
        Assert.Null(_query);
        Assert.NotNull(twice);
    }
}
