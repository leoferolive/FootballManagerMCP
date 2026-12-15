using System.Net;
using McpServer.Tools;

namespace FootballManager.Tests;

/// <summary>What the MCP server does with the plan token: passes it on with an apply, and reports the API's refusal.</summary>
public class PlanTokenToolTests
{
    [Fact]
    public void The_query_carries_the_token_only_with_an_apply()
    {
        Assert.Equal("apply=false", PlanTokenQuery.Of(false, "tok"));
        Assert.Equal("apply=true", PlanTokenQuery.Of(true, null));
        Assert.Equal("apply=true", PlanTokenQuery.Of(true, "  "));
        Assert.Equal("apply=true&planToken=a.b-c_d", PlanTokenQuery.Of(true, " a.b-c_d "));
        Assert.Equal("apply=true&planToken=a%2Bb", PlanTokenQuery.Of(true, "a+b"));
    }

    [Fact]
    public void A_409_reads_as_the_reason_and_what_to_do()
    {
        var text = ProblemFormatter.Describe(HttpStatusCode.Conflict,
            """{"title":"The plan no longer matches what was shown.","status":409,"detail":"The game's date changed since the dry run (2026-10-06, now 2026-10-07). Nothing was changed. Run the dry run again and show the user the new plan."}""");

        Assert.StartsWith("The plan no longer matches what was shown. The game's date changed", text);
        Assert.Contains("Run the dry run again", text);
    }

    [Fact]
    public void A_missing_token_is_a_400_naming_the_argument()
    {
        var text = ProblemFormatter.Describe(HttpStatusCode.BadRequest,
            """{"title":"x","status":400,"errors":{"planToken":["Applying needs the planToken from this tool's dry run."]}}""");

        Assert.StartsWith("Invalid parameters - planToken: Applying needs the planToken", text);
    }

    [Fact]
    public void A_400_naming_a_stat_is_recognised_so_the_valid_names_are_added()
    {
        Assert.True(CompetitionsTools.NamesStat("""{"errors":{"Stats[0]":["bad"]}}"""));
        Assert.True(CompetitionsTools.NamesStat("""{"errors":{"SortBy":["bad"]}}"""));
        Assert.False(CompetitionsTools.NamesStat("""{"errors":{"Limit":["bad"]}}"""));
    }
}
