using System.Text;
using FluentResults;
using FootballManager.Application.ResultErrors;

namespace FootballManager.Application.CareerNotes;

/// <summary>Career notes can't be used: the folder isn't configured, or writing is switched off.</summary>
public class NotesUnavailableError(string message) : Error(message) { }

/// <summary>The notes repository and its remote have diverged in a way that can't be merged by itself: nothing was changed.</summary>
public class NotesConflictError(string message) : Error(message) { }

public interface ICareerNotesService
{
    Task<Result<NotesListing>> ListAsync(string? save, string? season, CancellationToken cancellationToken = default);

    Task<Result<NoteContent>> ReadAsync(string save, string? season, string? topic, CancellationToken cancellationToken = default);

    Task<Result<NoteWriteReport>> WriteAsync(NoteWriteCommand command, CancellationToken cancellationToken = default);

    Task<Result<NoteSyncReport>> SyncStatusAsync(CancellationToken cancellationToken = default);

    Task<Result<NoteSyncReport>> SyncPullAsync(CancellationToken cancellationToken = default);

    Task<Result<NoteSyncReport>> SyncPushAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// The notes of the careers: Markdown files in &lt;root&gt;/&lt;save&gt;[/&lt;season&gt;]/&lt;topic&gt;.md, read and written as UTF-8 without a
/// BOM, under the size limit, and never outside the root. Doesn't touch the game.
/// </summary>
public sealed partial class CareerNotesService(CareerNotesOptions options) : ICareerNotesService
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    // One write (file and git) at a time.
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    public async Task<Result<NotesListing>> ListAsync(string? save, string? season, CancellationToken cancellationToken = default)
    {
        if (Root() is not { } root)
        {
            return NotConfigured<NotesListing>();
        }

        var (listed, sync) = await ReadSyncedAsync(root, () => ListCoreAsync(save, season), cancellationToken);
        return listed.IsSuccess ? Result.Ok(listed.Value with { Sync = sync }) : listed;
    }

    private Task<Result<NotesListing>> ListCoreAsync(string? save, string? season)
    {
        if (Root() is not { } root)
        {
            return Task.FromResult(NotConfigured<NotesListing>());
        }

        var saveName = string.IsNullOrWhiteSpace(save) ? null : save;
        var seasonName = string.IsNullOrWhiteSpace(season) ? null : season;

        if (saveName is null && seasonName is not null)
        {
            return Task.FromResult(Result.Fail<NotesListing>(new ValidationError("save", ["season needs a save."])));
        }

        if (saveName is not null)
        {
            var folder = CareerNotesPaths.Folder(root, saveName, seasonName, out _);

            if (folder.IsFailed)
            {
                return Task.FromResult(folder.ToResult<NotesListing>());
            }
        }

        var saves = new List<NoteSaveListing>();

        foreach (var saveDirectory in Directories(root).Where(d => saveName is null || string.Equals(Path.GetFileName(d), saveName.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            var seasons = Directories(saveDirectory)
                .Where(d => seasonName is null || string.Equals(Path.GetFileName(d), seasonName.Trim(), StringComparison.OrdinalIgnoreCase))
                .Select(d => new NoteSeasonListing(Path.GetFileName(d), Files(d)))
                .OrderBy(s => s.Season, StringComparer.Ordinal)
                .ToList();

            saves.Add(new NoteSaveListing(Path.GetFileName(saveDirectory), seasonName is null ? Files(saveDirectory) : [], seasons));
        }

        if (saveName is not null && saves.Count == 0)
        {
            return Task.FromResult(Result.Fail<NotesListing>(new EntityDoesNotExistError(
                $"No notes for save '{saveName}'. Saves with notes: {Names(Directories(root))}.")));
        }

        return Task.FromResult(Result.Ok(new NotesListing(saves.OrderBy(s => s.Save, StringComparer.OrdinalIgnoreCase).ToList())));
    }

    public async Task<Result<NoteContent>> ReadAsync(string save, string? season, string? topic, CancellationToken cancellationToken = default)
    {
        if (Root() is not { } root)
        {
            return NotConfigured<NoteContent>();
        }

        var (read, sync) = await ReadSyncedAsync(root, () => ReadCoreAsync(root, save, season, topic, cancellationToken), cancellationToken);
        return read.IsSuccess ? Result.Ok(read.Value with { Sync = sync }) : read;
    }

    private async Task<Result<NoteContent>> ReadCoreAsync(string root, string save, string? season, string? topic, CancellationToken cancellationToken)
    {
        var located = CareerNotesPaths.File(root, save, season, topic);

        if (located.IsFailed)
        {
            return located.ToResult<NoteContent>();
        }

        var file = new FileInfo(located.Value.FullPath);

        if (!file.Exists)
        {
            var folder = file.Directory!;
            var existing = folder.Exists ? Names(Files(folder.FullName).Select(f => f.Name)) : "(the folder doesn't exist)";
            return Result.Fail(new EntityDoesNotExistError($"No note at {located.Value.RelativePath}. Notes in that folder: {existing}. Use list_career_notes to see what exists."));
        }

        if (file.Length > CareerNotesOptions.MaxFileBytes)
        {
            return Result.Fail(new ValidationError("topic", [$"{located.Value.RelativePath} is larger than {CareerNotesOptions.MaxFileBytes / 1024} KB."]));
        }

        var text = await ReadTextAsync(file.FullName, cancellationToken);

        if (text.IsFailed)
        {
            return text.ToResult<NoteContent>();
        }

        var topicName = Path.GetFileNameWithoutExtension(file.Name);
        return Result.Ok(new NoteContent(save.Trim(), string.IsNullOrWhiteSpace(season) ? null : season.Trim(), topicName, located.Value.RelativePath,
            file.Length, new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero), text.Value, null));
    }

    public async Task<Result<NoteWriteReport>> WriteAsync(NoteWriteCommand command, CancellationToken cancellationToken = default)
    {
        if (Root() is not { } root)
        {
            return NotConfigured<NoteWriteReport>();
        }

        if (!command.DryRun && !options.Write)
        {
            return Result.Fail(new NotesUnavailableError(
                "Writing career notes is switched off (MCPFM_NOTES_WRITE=false). A dry run still works; reading doesn't need it."));
        }

        var located = CareerNotesPaths.File(root, command.Save, command.Season, command.Topic);

        if (located.IsFailed)
        {
            return located.ToResult<NoteWriteReport>();
        }

        if (command.Content is null || command.Content.Contains('\0'))
        {
            return Result.Fail(new ValidationError("content", ["content is required and can't contain NUL characters."]));
        }

        if (command.Mode == NoteWriteMode.Section && string.IsNullOrWhiteSpace(NoteText.SectionName(command.Section ?? string.Empty)))
        {
            return Result.Fail(new ValidationError("section", ["section is required with mode Section: the heading text, with or without '## '."]));
        }

        if (command.Mode == NoteWriteMode.Section && command.Section!.AsSpan().IndexOfAny('\r', '\n') >= 0)
        {
            return Result.Fail(new ValidationError("section", ["section is one heading line: it can't contain line breaks."]));
        }

        await _writeLock.WaitAsync(cancellationToken);

        try
        {
            return await WriteLockedAsync(root, command, located.Value, cancellationToken);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private async Task<Result<NoteWriteReport>> WriteLockedAsync(
        string root, NoteWriteCommand command, CareerNotesPaths.Located located, CancellationToken cancellationToken)
    {
        var warnings = new List<string>();

        // With git on, bring in what other writers pushed first (the rule: every access syncs first), so this commit doesn't
        // diverge from the remote. Best effort: a pull that fails for another reason (offline, no upstream) is a warning; a
        // conflict refuses the write.
        var didPull = false;
        string? pullWarning = null;

        if (!command.DryRun && options.Git)
        {
            var pulled = await PullAsync(root, cancellationToken);

            if (pulled.Conflict)
            {
                return Result.Fail(new NotesConflictError(
                    $"The write was refused and the file is untouched: the notes repository conflicts with the remote in {string.Join(", ", pulled.ConflictFiles)}. " +
                    "The pull was aborted and nothing was lost. Resolve it by hand in the notes repository (git pull --rebase), then write again."));
            }

            didPull = pulled.Pulled;

            if (pulled.Warning is not null)
            {
                warnings.Add(pulled.Warning);
                pullWarning = pulled.Warning;
            }

            // The pull may have changed the tree (a folder or file replaced): check the path again, links included, right
            // before touching it.
            var relocated = CareerNotesPaths.File(root, command.Save, command.Season, command.Topic);

            if (relocated.IsFailed)
            {
                return relocated.ToResult<NoteWriteReport>();
            }

            located = relocated.Value;
        }

        var path = located.FullPath;
        var exists = File.Exists(path);
        var original = string.Empty;

        if (exists)
        {
            var read = await ReadTextAsync(path, cancellationToken);

            if (read.IsFailed)
            {
                return read.ToResult<NoteWriteReport>();
            }

            original = read.Value;
        }

        var eol = original.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var before = NoteText.Lines(NoteText.Normalize(original));
        var content = NoteText.Normalize(command.Content);
        bool? sectionCreated = null;

        List<string> after;

        switch (command.Mode)
        {
            case NoteWriteMode.Replace:
                after = NoteText.Lines(content);
                break;
            case NoteWriteMode.Append:
                after = NoteText.Append(before, content);
                break;
            default:
                after = NoteText.ReplaceSection(before, command.Section!, content, out var created);
                sectionCreated = created;
                break;
        }

        var newText = NoteText.Join(after).Replace("\n", eol);
        var size = Utf8.GetByteCount(newText);

        if (size > CareerNotesOptions.MaxFileBytes)
        {
            return Result.Fail(new ValidationError("content",
                [$"The file would be {size / 1024} KB, over the {CareerNotesOptions.MaxFileBytes / 1024} KB limit. Split the note (e.g. a new topic) or shorten it."]));
        }

        var changed = !exists || !string.Equals(NoteText.Join(before), NoteText.Join(after), StringComparison.Ordinal);
        var diff = NoteDiff.Create(before, after, exists ? "a/" + located.RelativePath : "/dev/null", "b/" + located.RelativePath);
        NoteGitResult? git = null;
        var written = false;

        if (!command.DryRun && changed)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                await WriteAtomicAsync(path, newText, cancellationToken);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return Result.Fail(new NotesUnavailableError(
                    $"{located.RelativePath} couldn't be written ({exception.Message}). Check that the API may write to the notes folder and that no program holds the file open."));
            }

            written = true;

            if (options.Git)
            {
                git = await CommitAsync(root, path, command, warnings, cancellationToken);
            }
        }
        else if (!command.DryRun && options.Git)
        {
            warnings.Add("Nothing changed, so nothing was written or committed.");
        }

        var topic = Path.GetFileNameWithoutExtension(path);
        var sync = options.Git && !command.DryRun ? await InfoAsync(root, didPull, pullWarning, cancellationToken) : null;
        return Result.Ok(new NoteWriteReport(
            command.Save.Trim(), string.IsNullOrWhiteSpace(command.Season) ? null : command.Season.Trim(), topic, located.RelativePath, command.Mode,
            command.DryRun, written, !exists, changed, sectionCreated, written ? size : exists ? Utf8.GetByteCount(original) : 0, diff, git, warnings, sync));
    }

    private async Task<NoteGitResult> CommitAsync(string root, string path, NoteWriteCommand command, List<string> warnings, CancellationToken cancellationToken)
    {
        var scope = string.IsNullOrWhiteSpace(command.Season) ? command.Save.Trim() : $"{command.Save.Trim()}/{command.Season.Trim()}";
        var message = $"notes({scope}): {Path.GetFileNameWithoutExtension(path)} via MCPFM";
        var inside = await GitAsync(root, ["rev-parse", "--is-inside-work-tree"], cancellationToken);

        if (!inside.Ok)
        {
            warnings.Add($"The note was written, but not committed: the notes folder isn't inside a git repository ({inside.Output}).");
            return new NoteGitResult(false, false);
        }

        var add = await GitAsync(root, ["add", "--", path], cancellationToken);

        if (!add.Ok)
        {
            warnings.Add($"The note was written, but git add failed: {add.Output}");
            return new NoteGitResult(false, false);
        }

        var staged = await GitAsync(root, ["diff", "--cached", "--quiet", "--", path], cancellationToken);

        if (staged.ExitCode == 0)
        {
            warnings.Add("git has nothing new to commit for this note.");
            return new NoteGitResult(false, false);
        }

        var commit = await GitAsync(root, ["commit", "-m", message, "--", path], cancellationToken);

        if (!commit.Ok)
        {
            warnings.Add($"The note was written, but git commit failed: {commit.Output}");
            return new NoteGitResult(false, false);
        }

        if (!options.GitPush)
        {
            return new NoteGitResult(true, false);
        }

        var push = await GitAsync(root, ["push"], cancellationToken);

        if (!push.Ok)
        {
            warnings.Add($"The note was written and committed, but git push failed: {push.Output}");
            return new NoteGitResult(true, false);
        }

        return new NoteGitResult(true, true);
    }

    private static async Task WriteAtomicAsync(string path, string text, CancellationToken cancellationToken)
    {
        // A fresh, unpredictable name created with CreateNew: a file or link planted at the temporary name is never
        // opened (and followed); the rename then replaces the note's directory entry, never a link's target.
        var temporary = $"{path}.{Guid.NewGuid():N}.mcpfm-tmp";

        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous))
            {
                var bytes = Utf8.GetBytes(text);
                await stream.WriteAsync(bytes, cancellationToken);
            }

            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }
    }

    private static async Task<Result<string>> ReadTextAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            var bytes = await File.ReadAllBytesAsync(path, cancellationToken);
            var text = Utf8.GetString(bytes);
            return Result.Ok(text.TrimStart('\uFEFF'));
        }
        catch (DecoderFallbackException)
        {
            return Result.Fail(new ValidationError("topic", ["The file isn't valid UTF-8, so it isn't touched."]));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Result.Fail(new NotesUnavailableError($"The note couldn't be read ({exception.Message})."));
        }
    }

    private string? Root() => string.IsNullOrWhiteSpace(options.Path) ? null : options.Path;

    private static Result<T> NotConfigured<T>() => Result.Fail<T>(new NotesUnavailableError(
        "Career notes aren't configured: set MCPFM_NOTES_PATH (or CareerNotes:Path in the API's appsettings) to the notes folder, e.g. the FM27 'Save' folder, and restart the API."));

    private static IEnumerable<string> Directories(string path)
    {
        if (!Directory.Exists(path))
        {
            return [];
        }

        return Directory.EnumerateDirectories(path)
            .Where(d => !Path.GetFileName(d).StartsWith('.') && !CareerNotesPaths.IsLink(d))
            .OrderBy(d => d, StringComparer.OrdinalIgnoreCase);
    }

    private static List<NoteFileInfo> Files(string directory)
    {
        return Directory.EnumerateFiles(directory, "*" + CareerNotesPaths.Extension)
            .Where(f => !CareerNotesPaths.IsLink(f))
            .Select(f => new FileInfo(f))
            .OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
            .Select(f => new NoteFileInfo(Path.GetFileNameWithoutExtension(f.Name), f.Length, new DateTimeOffset(f.LastWriteTimeUtc, TimeSpan.Zero)))
            .ToList();
    }

    private static string Names(IEnumerable<string> paths)
    {
        var names = paths.Select(p => Path.GetFileName(p)).ToList();
        return names.Count == 0 ? "none" : string.Join(", ", names);
    }
}
