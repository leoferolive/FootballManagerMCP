using FootballManager.Api.Extensions;
using Microsoft.Extensions.Configuration;

namespace FootballManager.Tests;

public class KnownGameVersionsConfigurationTests
{
    private static KnownGameVersionsAccess Read(Dictionary<string, string?> values) =>
        new(KnownGameVersionsConfiguration.Read(new ConfigurationBuilder().AddInMemoryCollection(values).Build()));

    // Only to keep the test's intent readable.
    private sealed record KnownGameVersionsAccess(FootballManager.Application.Status.KnownGameVersions Table);

    [Fact]
    public void A_missing_section_is_the_built_in_table()
    {
        var table = Read([]).Table;

        Assert.Equal(3, table.All.Count);
        Assert.Empty(table.Problems);
    }

    [Fact]
    public void A_list_is_merged_into_the_table()
    {
        var table = Read(new()
        {
            ["KnownGameVersions:0:Version"] = "27.2.0.1",
            ["KnownGameVersions:0:ReadsTested"] = "true"
        }).Table;

        Assert.True(table.Find("27.2.0.1")!.ReadsTested);
        Assert.Empty(table.Problems);
    }

    [Fact]
    public void A_section_written_as_an_object_is_reported_not_ignored()
    {
        var table = Read(new() { ["KnownGameVersions:Version"] = "27.2.0.1" }).Table;

        Assert.Null(table.Find("27.2.0.1"));
        Assert.Contains("must be a list", Assert.Single(table.Problems));
    }

    [Fact]
    public void A_misspelled_setting_is_reported()
    {
        var table = Read(new()
        {
            ["KnownGameVersions:0:Version"] = "27.2.0.1",
            ["KnownGameVersions:0:WriteTested"] = "true"
        }).Table;

        Assert.False(table.Find("27.2.0.1")!.WritesTested);
        Assert.Contains("WriteTested", Assert.Single(table.Problems));
    }
}
