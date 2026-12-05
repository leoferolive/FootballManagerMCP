namespace McpServer.Autostart;

/// <summary>Finds the dotnet executable as a full path (DOTNET_HOST_PATH, this process if it is dotnet, then the PATH).</summary>
public static class DotnetLocator
{
    public static string ExecutableName { get; } = OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet";

    public static string? Find() => Find(
        Environment.GetEnvironmentVariable("DOTNET_HOST_PATH"), Environment.ProcessPath, Environment.GetEnvironmentVariable("PATH"), File.Exists);

    public static string? Find(string? hostPath, string? processPath, string? pathVariable, Func<string, bool> fileExists)
    {
        if (!string.IsNullOrWhiteSpace(hostPath) && Path.IsPathRooted(hostPath) && fileExists(hostPath))
        {
            return hostPath;
        }

        if (processPath is not null
            && Path.GetFileNameWithoutExtension(processPath).Equals("dotnet", StringComparison.OrdinalIgnoreCase)
            && fileExists(processPath))
        {
            return processPath;
        }

        // Only absolute PATH entries: an empty or relative one means the current directory.
        foreach (var entry in (pathVariable ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var directory = entry.Trim().Trim('"');
            if (!Path.IsPathRooted(directory))
            {
                continue;
            }

            var candidate = Path.Combine(directory, ExecutableName);
            if (fileExists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }
}
