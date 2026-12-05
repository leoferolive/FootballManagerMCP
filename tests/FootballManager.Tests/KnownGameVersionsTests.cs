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

        Assert.Equal(3, versions.All.Count);
        Assert.True(versions.Find("27.0.0.2493426")!.WritesTested);
        Assert.False(versions.Find("27.1.1.2511875")!.WritesTested);
        Assert.Null(versions.Find("27.2.0.1"));
        Assert.Null(versions.Find(null));
        Assert.Equal(versions.All.Count, KnownGameVersions.BuiltIn.All.Count);
    }

    [Fact]
    public void A_configured_version_extends_the_table()
    {
        var versions = KnownGameVersions.Create([Entry("27.2.0.1", reads: true, writes: true, note: "  Mine.  ")]);

        Assert.Equal(4, versions.All.Count);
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

        Assert.Equal(3, versions.All.Count);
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
    public void An_entry_without_a_version_is_rejected(string? version)
    {
        var error = Assert.Throws<InvalidOperationException>(() => KnownGameVersions.Create([Entry(version)]));

        Assert.Contains("KnownGameVersions[0]", error.Message);
        Assert.Contains("Version is required", error.Message);
    }

    [Fact]
    public void A_version_with_whitespace_inside_is_rejected()
    {
        var error = Assert.Throws<InvalidOperationException>(() => KnownGameVersions.Create([Entry("27.2 0.1")]));

        Assert.Contains("whitespace", error.Message);
    }

    [Fact]
    public void A_repeated_version_is_rejected()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            KnownGameVersions.Create([Entry("27.2.0.1"), Entry("27.2.0.1", writes: true)]));

        Assert.Contains("KnownGameVersions[1]", error.Message);
        Assert.Contains("more than once", error.Message);
    }

    [Fact]
    public void Writes_tested_without_reads_tested_is_rejected()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            KnownGameVersions.Create([Entry("27.2.0.1", reads: false, writes: true)]));

        Assert.Contains("WritesTested without ReadsTested", error.Message);
    }

    [Fact]
    public void Every_problem_is_reported_at_once()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            KnownGameVersions.Create([Entry(null), Entry("27.2.0.1", reads: false, writes: true)]));

        Assert.Contains("KnownGameVersions[0]", error.Message);
        Assert.Contains("KnownGameVersions[1]", error.Message);
    }
}
