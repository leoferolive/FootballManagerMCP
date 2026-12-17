using FootballManager.Application.Status;

namespace FootballManager.Tests;

public class KnownGameVersionsTests
{
    private static KnownGameVersionSettings Entry(string? version, bool reads = true, bool writes = false, string? note = null) =>
        new() { Version = version, ReadsTested = reads, WritesTested = writes, Note = note };

    [Fact]
    public void Without_configuration_the_table_is_the_built_in_one()
    {
        var versions = KnownGameVersions.Create(null);

        Assert.Equal(5, versions.All.Count);
        var latest = versions.Find("27.2.1.2536568")!;
        Assert.True(latest.ReadsTested);
        Assert.True(latest.WritesTested);
        Assert.True(versions.Find("27.0.0.2493426")!.WritesTested);
        Assert.False(versions.Find("27.1.1.2511875")!.WritesTested);
        var current = versions.Find("27.2.0.2531741")!;
        Assert.True(current.ReadsTested);
        Assert.True(current.WritesTested);
        Assert.Contains("#154", current.Note);
        Assert.Null(versions.Find("27.2.0.1"));
        Assert.Null(versions.Find(null));
        Assert.Equal(versions.All.Count, KnownGameVersions.BuiltIn.All.Count);
    }

    [Fact]
    public void A_configured_version_extends_the_table()
    {
        var versions = KnownGameVersions.Create([Entry("27.2.0.1", reads: true, writes: true, note: "  Mine.  ")]);

        Assert.Equal(6, versions.All.Count);
        var known = versions.Find("27.2.0.1")!;
        Assert.True(known.ReadsTested);
        Assert.True(known.WritesTested);
        Assert.Equal("Mine.", known.Note);
        Assert.NotNull(versions.Find("27.0.0.2493426"));
    }

    [Fact]
    public void A_configured_version_already_in_the_table_overrides_it()
    {
        var versions = KnownGameVersions.Create([Entry("27.1.1.2511875", reads: true, writes: true)]);

        Assert.Equal(5, versions.All.Count);
        Assert.True(versions.Find("27.1.1.2511875")!.WritesTested);
        Assert.Equal("Marked as tested in the configuration.", versions.Find("27.1.1.2511875")!.Note);
    }

    [Fact]
    public void An_override_does_not_change_the_built_in_default()
    {
        _ = KnownGameVersions.Create([Entry("27.1.1.2511875", reads: false, writes: false)]);

        Assert.True(KnownGameVersions.BuiltIn.Find("27.1.1.2511875")!.ReadsTested);
    }

    [Fact]
    public void The_version_is_trimmed_before_matching()
    {
        var versions = KnownGameVersions.Create([Entry(" 27.2.0.1 ")]);

        Assert.NotNull(versions.Find("27.2.0.1"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void An_entry_without_a_version_is_ignored_and_reported(string? version)
    {
        var versions = KnownGameVersions.Create([Entry(version)]);

        Assert.Equal(5, versions.All.Count);
        var problem = Assert.Single(versions.Problems);
        Assert.Contains("KnownGameVersions[0]", problem);
        Assert.Contains("Version is required", problem);
    }

    [Fact]
    public void A_version_with_whitespace_inside_is_ignored_and_reported()
    {
        var versions = KnownGameVersions.Create([Entry("27.2 0.1")]);

        Assert.Equal(5, versions.All.Count);
        Assert.Contains("whitespace", Assert.Single(versions.Problems));
    }

    [Fact]
    public void A_repeated_version_drops_every_copy_and_keeps_the_built_in_entry()
    {
        var versions = KnownGameVersions.Create(
            [Entry("27.2.0.1"), Entry("27.1.1.2511875", writes: true), Entry("27.1.1.2511875", writes: true)]);

        Assert.NotNull(versions.Find("27.2.0.1"));
        Assert.False(versions.Find("27.1.1.2511875")!.WritesTested);
        var problem = Assert.Single(versions.Problems);
        Assert.Contains("more than once", problem);
        Assert.Contains("KnownGameVersions[1], KnownGameVersions[2]", problem);
    }

    [Fact]
    public void An_invalid_copy_of_a_repeated_version_still_drops_the_valid_one()
    {
        var versions = KnownGameVersions.Create(
            [Entry("27.1.1.2511875", reads: true, writes: true), Entry("27.1.1.2511875", reads: false, writes: true)]);

        Assert.False(versions.Find("27.1.1.2511875")!.WritesTested);
        Assert.Equal(2, versions.Problems.Count);
        Assert.Contains(versions.Problems, problem => problem.Contains("WritesTested without ReadsTested"));
        Assert.Contains(versions.Problems, problem => problem.Contains("KnownGameVersions[0], KnownGameVersions[1]"));
    }

    [Fact]
    public void Writes_tested_without_reads_tested_is_ignored_and_reported()
    {
        var versions = KnownGameVersions.Create([Entry("27.2.0.1", reads: false, writes: true)]);

        Assert.Null(versions.Find("27.2.0.1"));
        Assert.Contains("WritesTested without ReadsTested", Assert.Single(versions.Problems));
    }

    [Fact]
    public void Good_entries_survive_next_to_bad_ones_and_every_problem_is_reported()
    {
        var versions = KnownGameVersions.Create(
            [Entry(null), Entry("27.2.0.1", reads: false, writes: true), Entry("27.3.0.1")],
            ["KnownGameVersions must be a list."]);

        Assert.NotNull(versions.Find("27.3.0.1"));
        Assert.Equal(3, versions.Problems.Count);
    }

    [Fact]
    public void Without_problems_the_list_is_empty()
    {
        Assert.Empty(KnownGameVersions.BuiltIn.Problems);
    }
}
