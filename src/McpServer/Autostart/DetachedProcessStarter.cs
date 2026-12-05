using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace McpServer.Autostart;

/// <summary>
/// Starts the API so that it outlives this MCP server and shares nothing with it:
/// - stdin is NUL and stdout/stderr go to a log file (%LOCALAPPDATA%\MCPFM\logs\api-yyyyMMdd.log). The MCP server's own
///   stdout is the JSON-RPC channel, and an inherited pipe would also keep the client waiting for it to close;
/// - only those handles are inherited (PROC_THREAD_ATTRIBUTE_HANDLE_LIST), not the MCP server's pipes;
/// - CREATE_BREAKAWAY_FROM_JOB takes it out of the job object a client may put the MCP server in (kill-on-close). Where
///   the job doesn't allow breakaway the call is retried without it: the API then lives and dies with the MCP server.
/// No window, new process group. Off Windows /bin/sh redirects the streams to NUL and the log file and execs the API.
/// </summary>
public sealed class DetachedProcessStarter(string logDirectory, Action<string>? log = null) : IApiProcessStarter
{
    public static string DefaultLogDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MCPFM", "logs");

    public IStartedApiProcess Start(ApiLaunchCommand command)
    {
        Directory.CreateDirectory(logDirectory);
        var logPath = Path.Combine(logDirectory, $"api-{DateTime.Now:yyyyMMdd}.log");

        return OperatingSystem.IsWindows()
            ? StartWindows(command, logPath, log ?? (_ => { }))
            : StartPortable(command, logPath);
    }

    /// <summary>The command line for CreateProcess: each argument quoted when it needs it.</summary>
    public static string BuildCommandLine(ApiLaunchCommand command) =>
        string.Join(' ', new[] { command.FileName }.Concat(command.Arguments).Select(Quote));

    public static string Quote(string argument)
    {
        if (argument.Length > 0 && argument.IndexOfAny([' ', '\t', '"']) < 0)
        {
            return argument;
        }

        // Backslashes only need doubling in front of a quote (and at the end, in front of the closing one).
        var quoted = new StringBuilder("\"");
        var backslashes = 0;
        foreach (var c in argument)
        {
            if (c == '\\')
            {
                backslashes++;
                continue;
            }

            if (c == '"')
            {
                quoted.Append('\\', backslashes * 2 + 1).Append('"');
            }
            else
            {
                quoted.Append('\\', backslashes).Append(c);
            }

            backslashes = 0;
        }

        return quoted.Append('\\', backslashes * 2).Append('"').ToString();
    }

    // The shell opens the log and execs the API with stdin/stdout/stderr pointing straight at NUL and the file, so the
    // output keeps reaching the log after this wrapper is disposed or the MCP server exits (no pipe for it to drain).
    public const string PortableLauncherScript = "log=\"$1\"; shift; exec \"$@\" </dev/null >>\"$log\" 2>&1";

    /// <summary>The /bin/sh arguments used off Windows: the script, $0, the log path, then the command.</summary>
    public static IReadOnlyList<string> BuildPortableArguments(ApiLaunchCommand command, string logPath) =>
        ["-c", PortableLauncherScript, "mcpfm-api", logPath, command.FileName, .. command.Arguments];

    private static IStartedApiProcess StartPortable(ApiLaunchCommand command, string logPath)
    {
        var info = new ProcessStartInfo("/bin/sh")
        {
            WorkingDirectory = command.WorkingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var argument in BuildPortableArguments(command, logPath))
        {
            info.ArgumentList.Add(argument);
        }

        var process = Process.Start(info) ?? throw new InvalidOperationException("The process didn't start.");
        return new PortableProcess(process, logPath);
    }

    private sealed class PortableProcess(Process process, string logPath) : IStartedApiProcess
    {
        public int Id => process.Id;

        public bool HasExited => process.HasExited;

        public string? LogPath => logPath;

        public void Dispose() => process.Dispose();
    }

    // Holds the process handle: a PID can be reused once the process is gone, a handle can't.
    private sealed class WindowsProcess(IntPtr handle, int id, string logPath) : IStartedApiProcess
    {
        public int Id => id;

        public bool HasExited => NativeMethods.WaitForSingleObject(handle, 0) != NativeMethods.WaitTimeout;

        public string? LogPath => logPath;

        public void Dispose() => NativeMethods.CloseHandle(handle);
    }

    /// <summary>
    /// A packaged client (Claude Desktop from the Microsoft Store) runs with file-system write virtualization: a new file
    /// under %LOCALAPPDATA% written by it, or by the API it starts, lands in the package's LocalCache folder instead.
    /// Returns where the log probably is in that case, or null when this process isn't packaged.
    /// </summary>
    public static string? VirtualizedPath(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        var length = 0u;
        if (NativeMethods.GetCurrentPackageFamilyName(ref length, null) != NativeMethods.InsufficientBuffer)
        {
            return null;   // APPMODEL_ERROR_NO_PACKAGE (15700) or unsupported: not packaged
        }

        var family = new StringBuilder((int)length);
        if (NativeMethods.GetCurrentPackageFamilyName(ref length, family) != 0)
        {
            return null;
        }

        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return path.StartsWith(local, StringComparison.OrdinalIgnoreCase)
            ? Path.Combine(local, "Packages", family.ToString(), "LocalCache", "Local", path[local.Length..].TrimStart(Path.DirectorySeparatorChar))
            : null;
    }

    private static WindowsProcess StartWindows(ApiLaunchCommand command, string logPath, Action<string> warn)
    {
        var inherit = new NativeMethods.SecurityAttributes { Length = Marshal.SizeOf<NativeMethods.SecurityAttributes>(), InheritHandle = true };

        var nul = NativeMethods.CreateFile("NUL", NativeMethods.GenericRead, NativeMethods.ShareReadWrite, ref inherit,
            NativeMethods.OpenExisting, 0, IntPtr.Zero);
        var nulError = Marshal.GetLastWin32Error();
        var log = NativeMethods.CreateFile(logPath, NativeMethods.FileAppendData, NativeMethods.ShareReadWrite, ref inherit,
            NativeMethods.OpenAlways, 0, IntPtr.Zero);
        var logError = Marshal.GetLastWin32Error();
        if (nul == NativeMethods.InvalidHandle || log == NativeMethods.InvalidHandle)
        {
            Close(nul);
            Close(log);
            throw new Win32Exception(nul == NativeMethods.InvalidHandle ? nulError : logError, $"Couldn't open {logPath} for the API's output.");
        }

        var attributeList = IntPtr.Zero;
        var handleArray = IntPtr.Zero;
        var initialized = false;
        try
        {
            var size = IntPtr.Zero;
            NativeMethods.InitializeProcThreadAttributeList(IntPtr.Zero, 1, 0, ref size);
            attributeList = Marshal.AllocHGlobal(size);
            if (!NativeMethods.InitializeProcThreadAttributeList(attributeList, 1, 0, ref size))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            initialized = true;

            // Exactly the two handles the child is given as its standard handles; no other inheritable handle of ours.
            handleArray = Marshal.AllocHGlobal(IntPtr.Size * 2);
            Marshal.WriteIntPtr(handleArray, 0, nul);
            Marshal.WriteIntPtr(handleArray, IntPtr.Size, log);
            if (!NativeMethods.UpdateProcThreadAttribute(attributeList, 0, NativeMethods.HandleListAttribute, handleArray,
                    (IntPtr)(IntPtr.Size * 2), IntPtr.Zero, IntPtr.Zero))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            var startup = new NativeMethods.StartupInfoEx
            {
                StartupInfo = new NativeMethods.StartupInfo
                {
                    Size = Marshal.SizeOf<NativeMethods.StartupInfoEx>(),
                    Flags = NativeMethods.UseStdHandles,
                    StdInput = nul,
                    StdOutput = log,
                    StdError = log
                },
                AttributeList = attributeList
            };

            const uint baseFlags = NativeMethods.ExtendedStartupInfoPresent | NativeMethods.CreateNoWindow | NativeMethods.CreateNewProcessGroup;
            var commandLine = BuildCommandLine(command);

            if (!TryCreate(command, commandLine, baseFlags | NativeMethods.CreateBreakawayFromJob, ref startup, out var info, out var error))
            {
                // ERROR_ACCESS_DENIED: the job doesn't allow breakaway. Start inside it rather than not at all.
                if (error != NativeMethods.ErrorAccessDenied
                    || !TryCreate(command, commandLine, baseFlags, ref startup, out info, out error))
                {
                    throw new Win32Exception(error, $"Couldn't start {command.FileName}.");
                }

                warn("MCPFM: the client's job object doesn't allow breakaway, so the API runs inside it and will stop when this client " +
                     "closes the MCP server; the next tool call starts it again.");
            }

            NativeMethods.CloseHandle(info.Thread);
            var shown = VirtualizedPath(logPath) is { } virtualized
                ? $"{logPath} (this client is a packaged app, so the file is probably in {virtualized})"
                : logPath;
            return new WindowsProcess(info.Process, info.ProcessId, shown);
        }
        finally
        {
            if (attributeList != IntPtr.Zero)
            {
                if (initialized)
                {
                    NativeMethods.DeleteProcThreadAttributeList(attributeList);
                }

                Marshal.FreeHGlobal(attributeList);
            }

            if (handleArray != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(handleArray);
            }

            // The child has its own copies now.
            Close(nul);
            Close(log);
        }
    }

    private static bool TryCreate(
        ApiLaunchCommand command, string commandLine, uint flags, ref NativeMethods.StartupInfoEx startup,
        out NativeMethods.ProcessInformation info, out int error)
    {
        var buffer = new StringBuilder(commandLine, commandLine.Length + 1);
        var created = NativeMethods.CreateProcess(null, buffer, IntPtr.Zero, IntPtr.Zero, true, flags, IntPtr.Zero,
            command.WorkingDirectory, ref startup, out info);
        error = created ? 0 : Marshal.GetLastWin32Error();
        return created;
    }

    private static void Close(IntPtr handle)
    {
        if (handle != IntPtr.Zero && handle != NativeMethods.InvalidHandle)
        {
            NativeMethods.CloseHandle(handle);
        }
    }

    private static class NativeMethods
    {
        public const uint GenericRead = 0x80000000;
        public const uint FileAppendData = 0x00000004;
        public const uint ShareReadWrite = 0x00000003;
        public const uint OpenExisting = 3;
        public const uint OpenAlways = 4;
        public const uint UseStdHandles = 0x00000100;
        public const uint ExtendedStartupInfoPresent = 0x00080000;
        public const uint CreateNewProcessGroup = 0x00000200;
        public const uint CreateBreakawayFromJob = 0x01000000;
        public const uint CreateNoWindow = 0x08000000;
        public const int ErrorAccessDenied = 5;
        public const uint WaitTimeout = 0x102;
        public const int InsufficientBuffer = 122;
        public static readonly IntPtr HandleListAttribute = (IntPtr)0x00020002;
        public static readonly IntPtr InvalidHandle = new(-1);

        [StructLayout(LayoutKind.Sequential)]
        public struct SecurityAttributes
        {
            public int Length;
            public IntPtr SecurityDescriptor;
            [MarshalAs(UnmanagedType.Bool)] public bool InheritHandle;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct StartupInfo
        {
            public int Size;
            public string? Reserved;
            public string? Desktop;
            public string? Title;
            public int X, Y, XSize, YSize, XCountChars, YCountChars, FillAttribute;
            public uint Flags;
            public short ShowWindow;
            public short Reserved2;
            public IntPtr Reserved2Pointer;
            public IntPtr StdInput;
            public IntPtr StdOutput;
            public IntPtr StdError;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct StartupInfoEx
        {
            public StartupInfo StartupInfo;
            public IntPtr AttributeList;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct ProcessInformation
        {
            public IntPtr Process;
            public IntPtr Thread;
            public int ProcessId;
            public int ThreadId;
        }

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern IntPtr CreateFile(string fileName, uint access, uint share, ref SecurityAttributes security,
            uint creation, uint flags, IntPtr template);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool CloseHandle(IntPtr handle);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool InitializeProcThreadAttributeList(IntPtr list, int count, int flags, ref IntPtr size);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool UpdateProcThreadAttribute(IntPtr list, uint flags, IntPtr attribute, IntPtr value,
            IntPtr size, IntPtr previousValue, IntPtr returnSize);

        [DllImport("kernel32.dll")]
        public static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetCurrentPackageFamilyName(ref uint length, StringBuilder? name);

        [DllImport("kernel32.dll")]
        public static extern void DeleteProcThreadAttributeList(IntPtr list);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool CreateProcess(string? application, StringBuilder commandLine, IntPtr processAttributes,
            IntPtr threadAttributes, [MarshalAs(UnmanagedType.Bool)] bool inheritHandles, uint flags, IntPtr environment,
            string? currentDirectory, ref StartupInfoEx startup, out ProcessInformation info);
    }
}
