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

public sealed record NotesListing(IReadOnlyList<NoteSaveListing> Saves);

public sealed record NoteContent(string Save, string? Season, string Topic, string Path, long SizeBytes, DateTimeOffset ModifiedUtc, string Content);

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
    IReadOnlyList<string> Warnings);
