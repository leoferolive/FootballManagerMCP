namespace FootballManager.Application.CareerNotes;

public enum NoteWriteMode
{
    /// <summary>Replace the whole file (creating it when it doesn't exist).</summary>
    Replace,

    /// <summary>Add the content at the end of the file.</summary>
    Append,

    /// <summary>Replace one "## " section (added at the end when the file has no such section).</summary>
    Section
}

public sealed record NoteFileInfo(string Name, long SizeBytes, DateTimeOffset ModifiedUtc);

public sealed record NoteSeasonListing(string Season, IReadOnlyList<NoteFileInfo> Files);

public sealed record NoteSaveListing(string Save, IReadOnlyList<NoteFileInfo> Files, IReadOnlyList<NoteSeasonListing> Seasons);

public sealed record NotesListing(IReadOnlyList<NoteSaveListing> Saves, NoteSyncInfo? Sync = null);

public sealed record NoteContent(string Save, string? Season, string Topic, string Path, long SizeBytes, DateTimeOffset ModifiedUtc, string Content, NoteSyncInfo? Sync = null);

public sealed record NoteWriteCommand(
    string Save, string? Season, string? Topic, NoteWriteMode Mode, string Content, string? Section, bool DryRun);

public sealed record NoteGitResult(bool Committed, bool Pushed);

public sealed record NoteWriteReport(
    string Save,
    string? Season,
    string Topic,
    string Path,
    NoteWriteMode Mode,
    bool DryRun,
    bool Written,
    bool Created,
    bool Changed,
    bool? SectionCreated,
    long SizeBytes,
    string Diff,
    NoteGitResult? Git,
    IReadOnlyList<string> Warnings,
    NoteSyncInfo? Sync = null);

/// <summary>
/// The state of the notes repository against its remote (after a fetch), or the outcome of a pull or push.
/// <see cref="Succeeded"/> is false when the action didn't do what was asked (a conflict, a rejected push): the notes are
/// never lost, <see cref="Message"/> and <see cref="Conflicts"/> say why.
/// </summary>
public sealed record NoteSyncReport(
    string Action,
    bool Succeeded,
    string? Branch,
    string? Upstream,
    int? Ahead,
    int? Behind,
    IReadOnlyList<string> DirtyFiles,
    IReadOnlyList<string> Conflicts,
    string? Message,
    IReadOnlyList<string> Warnings);

/// <summary>
/// The sync state every notes answer carries when git is on. <see cref="Pulled"/> is true when this access pulled; false when
/// it was throttled (a pull succeeded within the interval, <see cref="At"/>) or failed (<see cref="Warning"/> says why, and the
/// local content, possibly stale, was served). Reads never fail because of a sync.
/// </summary>
public sealed record NoteSyncInfo(bool Pulled, DateTimeOffset? At, int? Behind, int? Ahead, string? Warning);
