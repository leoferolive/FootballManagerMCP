using FootballManager.Api.Extensions;
using FootballManager.Application.Status;
using Microsoft.Extensions.Configuration;

namespace FootballManager.Tests;

public class KnownGameVersionsConfigurationTests
{
    private static KnownGameVersions Read(Dictionary<string, string?> values) =>
        KnownGameVersionsConfiguration.Read(new ConfigurationBuilder().AddInMemoryCollection(values).Build());

    [Fact]
    public void A_missing_section_is_the_built_in_table()
    {
        var table = Read([]);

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
        });

        Assert.True(table.Find("27.2.0.1")!.ReadsTested);
        Assert.Empty(table.Problems);
    }

    [Fact]
    public void A_section_written_as_an_object_is_reported_not_ignored()
    {
        var table = Read(new() { ["KnownGameVersions:Version"] = "27.2.0.1" });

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
        });

        Assert.False(table.Find("27.2.0.1")!.WritesTested);
        Assert.Contains("WriteTested", Assert.Single(table.Problems));
    }

    [Fact]
    public void A_value_that_is_not_a_boolean_is_reported_not_fatal()
    {
        var table = Read(new()
        {
            ["KnownGameVersions:0:Version"] = "27.2.0.1",
            ["KnownGameVersions:0:ReadsTested"] = "yes",
            ["KnownGameVersions:1:Version"] = "27.3.0.1",
            ["KnownGameVersions:1:ReadsTested"] = "true"
        });

        Assert.Null(table.Find("27.2.0.1"));
        Assert.NotNull(table.Find("27.3.0.1"));
        Assert.Contains("KnownGameVersions[0]", Assert.Single(table.Problems));
    }

    [Fact]
    public void Problems_name_the_key_the_user_wrote()
    {
        var table = Read(new() { ["KnownGameVersions:3:Note"] = "no version" });

        Assert.Contains("KnownGameVersions[3]", Assert.Single(table.Problems));
    }
}
