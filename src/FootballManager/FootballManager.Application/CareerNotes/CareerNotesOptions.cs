namespace FootballManager.Application.CareerNotes;

/// <summary>
/// Where the career notes live and what is allowed with them. Configured with MCPFM_NOTES_PATH (or CareerNotes:Path),
/// MCPFM_NOTES_WRITE, MCPFM_NOTES_GIT and MCPFM_NOTES_GIT_PUSH (see <c>CareerNotesConfiguration</c> in the API).
/// </summary>
public sealed class CareerNotesOptions
{
    /// <summary>The largest a note file may be after a write, in bytes (UTF-8).</summary>
    public const int MaxFileBytes = 256 * 1024;

    /// <summary>The root folder (the "Save" folder). Null or empty: the tools say the notes aren't configured.</summary>
    public string? Path { get; init; }

    /// <summary>False refuses every real write (a dry run still works). There is no global READONLY mode yet, so this is the switch.</summary>
    public bool Write { get; init; } = true;

    /// <summary>Commit each write with the git CLI (the root must be inside a repository).</summary>
    public bool Git { get; init; }

    /// <summary>Push after each commit. Only with <see cref="Git"/>.</summary>
    public bool GitPush { get; init; }

    /// <summary>How long a git command may run before it is killed.</summary>
    public TimeSpan GitTimeout { get; init; } = TimeSpan.FromSeconds(30);
}
