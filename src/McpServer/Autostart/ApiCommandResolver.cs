namespace McpServer.Autostart;

/// <summary>
/// Finds what to run to start the API. In order:
/// 1. MCPFM_API_PATH: a FootballManager.Api.exe, a FootballManager.Api.dll (run with dotnet), a FootballManager.Api.csproj
///    (dotnet run) or a folder holding the exe;
/// 2. the published layout: Api\FootballManager.Api.exe next to the MCP server's folder (scripts\publish.ps1 and the
///    release zips put McpServer\ and Api\ side by side);
/// 3. running from source: FootballManager.Api.csproj found by walking up from the MCP server's folder (dotnet run).
/// </summary>
public static class ApiCommandResolver
{
    public const string ApiExeName = "FootballManager.Api.exe";

    private const string ApiProjectRelativePath = "src/FootballManager/FootballManager.Api/FootballManager.Api.csproj";

    private static readonly TimeSpan PublishedTimeout = TimeSpan.FromSeconds(30);

    // dotnet run compiles first, and two cold builds can take a while.
    private static readonly TimeSpan SourceTimeout = TimeSpan.FromSeconds(120);

    /// <summary>Returns the command, or null with <paramref name="error"/> saying what was missing.</summary>
    public static ApiLaunchCommand? Resolve(
        string? configuredPath, string baseDirectory, Uri apiUrl, Func<string, bool> fileExists, Func<string, bool> directoryExists, Func<string?> findDotnet, out string? error)
    {
        error = null;
        var urls = new[] { "--urls", apiUrl.GetLeftPart(UriPartial.Authority) };

        if (configuredPath is not null)
        {
            return FromConfiguredPath(configuredPath, urls, fileExists, directoryExists, findDotnet, out error);
        }

        var sibling = Path.GetFullPath(Path.Combine(baseDirectory, "..", "Api", ApiExeName));
        if (fileExists(sibling))
        {
            return Published(sibling, urls);
        }

        for (var directory = new DirectoryInfo(baseDirectory); directory is not null; directory = directory.Parent)
        {
            var project = Path.Combine(directory.FullName, ApiProjectRelativePath.Replace('/', Path.DirectorySeparatorChar));
            if (fileExists(project))
            {
                return WithDotnet(findDotnet, out error) is { } dotnet ? Source(dotnet, project, urls) : null;
            }
        }

        error = $"Couldn't find the API to start: there is no {sibling} (the published layout) and this isn't running from the " +
                $"source tree. Set {ApiAutostartOptions.PathSetting} to the full path of {ApiExeName}.";
        return null;
    }

    private static ApiLaunchCommand? FromConfiguredPath(
        string path, string[] urls, Func<string, bool> fileExists, Func<string, bool> directoryExists, Func<string?> findDotnet, out string? error)
    {
        error = null;

        if (directoryExists(path))
        {
            path = Path.Combine(path, ApiExeName);
        }

        if (!fileExists(path))
        {
            error = $"{ApiAutostartOptions.PathSetting} points to '{path}', which doesn't exist.";
            return null;
        }

        switch (Path.GetExtension(path).ToLowerInvariant())
        {
            case ".exe":
                return Published(path, urls);
            case ".dll":
                return WithDotnet(findDotnet, out error) is { } host
                    ? new ApiLaunchCommand(host, [path, .. urls], Path.GetDirectoryName(path)!, PublishedTimeout, $"API (dotnet) {path}")
                    : null;
            case ".csproj":
                return WithDotnet(findDotnet, out error) is { } dotnet ? Source(dotnet, path, urls) : null;
            default:
                error = $"{ApiAutostartOptions.PathSetting} must be a {ApiExeName}, a .dll, a .csproj or the folder with the exe, but it is '{path}'.";
                return null;
        }
    }

    // A full path, never the bare name: CreateProcess would look in the current directory first, where a cloned repo
    // could plant a dotnet.exe.
    private static string? WithDotnet(Func<string?> findDotnet, out string? error)
    {
        var dotnet = findDotnet();
        error = dotnet is null
            ? $"Couldn't find dotnet to start the API (needed for a .dll, a .csproj or the source tree). Install the .NET SDK, or set {ApiAutostartOptions.PathSetting} to a published {ApiExeName}."
            : null;
        return dotnet;
    }

    // The published API ignores launchSettings.json, so without --urls it would listen on :5000 (see Iniciar-API.cmd).
    private static ApiLaunchCommand Published(string exe, string[] urls) =>
        new(exe, urls, Path.GetDirectoryName(exe)!, PublishedTimeout, $"published API {exe}");

    // --no-launch-profile keeps launchSettings.json (Development, its own URL) out of it; --urls after "--" is what the API gets.
    private static ApiLaunchCommand Source(string dotnet, string project, string[] urls) =>
        new(dotnet, ["run", "--project", project, "--no-launch-profile", "--", .. urls],
            Path.GetDirectoryName(project)!, SourceTimeout, $"dotnet run {project}");
}
