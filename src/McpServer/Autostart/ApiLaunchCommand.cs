namespace McpServer.Autostart;

/// <summary>What to run to start the API, and how long to wait for it to answer.</summary>
/// <param name="FileName">The executable: FootballManager.Api.exe, or dotnet.</param>
/// <param name="Arguments">Arguments, one per item (quoted when the command line is built).</param>
/// <param name="WorkingDirectory">Where the process starts. Not what the API reads its settings from: it uses its own folder.</param>
/// <param name="StartupTimeout">How long to wait for /health. A dotnet run from source builds first, so it gets longer.</param>
/// <param name="Description">For the log and the error text, e.g. "published API at C:\...".</param>
public sealed record ApiLaunchCommand(
    string FileName,
    IReadOnlyList<string> Arguments,
    string WorkingDirectory,
    TimeSpan StartupTimeout,
    string Description);
