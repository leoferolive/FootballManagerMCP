using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using McpServer;

namespace FootballManager.Tests;

public class VersionTests
{
    // What Directory.Build.props stamps on the binaries: VersionPrefix plus an optional -VersionSuffix.
    public static string ExpectedVersion()
    {
        var props = XDocument.Load(RepoFile("Directory.Build.props"));
        var prefix = props.Descendants("VersionPrefix").Single().Value;
        var suffix = props.Descendants("VersionSuffix").SingleOrDefault()?.Value;
        return string.IsNullOrEmpty(suffix) ? prefix : $"{prefix}-{suffix}";
    }

    // The repo root is stamped into the test assembly at build (see the csproj), not found by walking up from the binaries:
    // those may sit outside the repo (dotnet test --artifacts-path, a shared output folder).
    private static string RepoFile(params string[] parts) => Path.Combine([RepoRoot, .. parts]);

    private static string RepoRoot =>
        typeof(VersionTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(a => a.Key == "RepoRoot").Value
        ?? throw new InvalidOperationException("RepoRoot metadata missing");

    [Fact]
    public void The_central_version_prefix_matches_the_plugins_version()
    {
        var props = XDocument.Load(RepoFile("Directory.Build.props"));
        var prefix = props.Descendants("VersionPrefix").Single().Value;
        var plugin = Regex.Match(
            File.ReadAllText(RepoFile("src", "Plugin", "FootballManager.Plugin", "Plugin.cs")),
            "public const string Version = \"([^\"]+)\"").Groups[1].Value;

        Assert.Equal(plugin, prefix);
    }

    [Fact]
    public void The_mcp_servers_version_is_the_clean_release_version()
    {
        Assert.Matches(@"^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$", BuildInfo.Version);
        Assert.Equal(ExpectedVersion(), BuildInfo.Version);
    }

    [Theory]
    [InlineData("0.13.1-br.1+abc123", "0.13.1-br.1")]
    [InlineData("1.0.0", "1.0.0")]
    [InlineData(null, "unknown")]
    public void Clean_drops_the_commit_suffix(string? version, string expected) =>
        Assert.Equal(expected, BuildInfo.Clean(version));
}
