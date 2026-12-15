using System.Text.RegularExpressions;
using FluentResults;

namespace FootballManager.Application.CareerNotes;

/// <summary>Keeping the notes repository in step with its remote: status (after a fetch), pull (rebase) and push.</summary>
public sealed partial class CareerNotesService
{
    private sealed record PullOutcome(bool Pulled, bool Conflict, IReadOnlyList<string> ConflictFiles, string? Warning, string? SkipReason = null);

    // When the last pull succeeded (UTC ticks, 0 = never): the read-triggered pulls are throttled by it.
    private long _lastPullTicks;

    public async Task<Result<NoteSyncReport>> SyncStatusAsync(CancellationToken cancellationToken = default)
    {
        var root = SyncRoot(requireWrite: false, out var unavailable);

        if (root is null)
        {
            return unavailable!;
        }

        await _writeLock.WaitAsync(cancellationToken);

        try
        {
            if (await NotARepositoryAsync(root, cancellationToken) is { } notRepo)
            {
                return notRepo;
            }

            var warnings = new List<string>();
            string? message = null;
            var hasUpstream = (await GitAsync(root, ["rev-parse", "--abbrev-ref", "--symbolic-full-name", "@{u}"], cancellationToken)).Ok;

            if (hasUpstream)
            {
                var fetch = await GitAsync(root, ["fetch", "--quiet"], cancellationToken);

                if (!fetch.Ok)
                {
                    warnings.Add($"git fetch failed, so ahead/behind may be out of date: {fetch.Output}");
                }
            }
            else
            {
                message = "The branch has no upstream (no remote tracking branch), so there is nothing to compare with.";
            }

            return Result.Ok(await ReportAsync(root, "status", true, message, [], warnings, cancellationToken));
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public async Task<Result<NoteSyncReport>> SyncPullAsync(CancellationToken cancellationToken = default)
    {
        var root = SyncRoot(requireWrite: true, out var unavailable);

        if (root is null)
        {
            return unavailable!;
        }

        await _writeLock.WaitAsync(cancellationToken);

        try
        {
            if (await NotARepositoryAsync(root, cancellationToken) is { } notRepo)
            {
                return notRepo;
            }

            if (!(await GitAsync(root, ["rev-parse", "--abbrev-ref", "--symbolic-full-name", "@{u}"], cancellationToken)).Ok)
            {
                return Result.Ok(await ReportAsync(root, "pull", false, "The branch has no upstream (no remote tracking branch): nothing to pull.", [], [], cancellationToken));
            }

            var pulled = await PullAsync(root, cancellationToken);

            if (pulled.Conflict)
            {
                return Result.Ok(await ReportAsync(root, "pull", false,
                    "The pull conflicts with local changes (or the repository has an unfinished merge/rebase). It was aborted and nothing was lost; resolve it by hand in the notes repository (git pull --rebase).",
                    pulled.ConflictFiles, pulled.Warning is null ? [] : [pulled.Warning], cancellationToken));
            }

            if (!pulled.Pulled)
            {
                return Result.Ok(await ReportAsync(root, "pull", false, pulled.Warning ?? "git pull failed.", [], [], cancellationToken));
            }

            return Result.Ok(await ReportAsync(root, "pull", true, "Pulled (rebase, local changes kept).", [], [], cancellationToken));
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public async Task<Result<NoteSyncReport>> SyncPushAsync(CancellationToken cancellationToken = default)
    {
        var root = SyncRoot(requireWrite: true, out var unavailable);

        if (root is null)
        {
            return unavailable!;
        }

        await _writeLock.WaitAsync(cancellationToken);

        try
        {
            if (await NotARepositoryAsync(root, cancellationToken) is { } notRepo)
            {
                return notRepo;
            }

            var push = await GitAsync(root, ["push"], cancellationToken);

            return Result.Ok(push.Ok
                ? await ReportAsync(root, "push", true, "Pushed.", [], [], cancellationToken)
                : await ReportAsync(root, "push", false, $"git push failed: {push.Output}", [], [], cancellationToken));
        }
        finally
        {
            _writeLock.Release();
        }
    }

    /// <summary>
    /// git pull --rebase --autostash. A rebase that stops on a conflict is aborted (the commits and the stash are put back);
    /// an autostash that doesn't re-apply cleanly is undone too, its changes staying in the stash. Skipped (not pulled, no
    /// warning) outside a repository or without an upstream: the commit and push report those themselves.
    /// </summary>
    private async Task<PullOutcome> PullAsync(string root, CancellationToken cancellationToken, TimeSpan? timeout = null)
    {
        var inside = await GitAsync(root, ["rev-parse", "--is-inside-work-tree"], cancellationToken);
        var upstream = inside.Ok ? await GitAsync(root, ["rev-parse", "--abbrev-ref", "--symbolic-full-name", "@{u}"], cancellationToken) : inside;

        if (!inside.Ok || !upstream.Ok)
        {
            return new PullOutcome(false, false, [], null, !inside.Ok ? "the notes folder isn't inside a git repository" : "the branch has no upstream");
        }

        // Never start on top of someone else's unfinished work (a merge, rebase, cherry-pick or unresolved conflict left by
        // hand): the clean-up below would throw it away. Report it as a conflict and touch nothing.
        var unfinished = await UnmergedAsync(root, cancellationToken);

        if (unfinished.Count == 0 && await InProgressAsync(root, cancellationToken) is { } operation)
        {
            unfinished = [operation];
        }

        if (unfinished.Count > 0)
        {
            return new PullOutcome(false, true, unfinished, null);
        }

        var headBefore = await GitAsync(root, ["rev-parse", "--verify", "HEAD"], cancellationToken);
        var stashBefore = await GitAsync(root, ["rev-parse", "-q", "--verify", "refs/stash"], cancellationToken);
        var pull = await GitAsync(root, ["pull", "--rebase", "--autostash"], cancellationToken, timeout);
        var conflicts = await UnmergedAsync(root, cancellationToken);

        if (pull.Ok && conflicts.Count == 0)
        {
            Interlocked.Exchange(ref _lastPullTicks, DateTimeOffset.UtcNow.UtcTicks);
            return new PullOutcome(true, false, [], null);
        }

        if (conflicts.Count > 0)
        {
            if (await RebaseInProgressAsync(root, cancellationToken))
            {
                // The rebase stopped on a commit: abort puts HEAD back and re-applies the autostash.
                await GitAsync(root, ["rebase", "--abort"], cancellationToken);
                return new PullOutcome(false, true, conflicts, null);
            }

            // The rebase finished but the autostash came back with conflict markers; git kept it in the stash. Go back to
            // exactly where we were: HEAD before the pull plus the stash (which applies cleanly there, its own base). Only
            // when that stash is provably the one this pull made: then the working tree holds nothing the stash doesn't.
            var stashAfter = await GitAsync(root, ["rev-parse", "-q", "--verify", "refs/stash"], cancellationToken);

            if (headBefore.Ok && stashAfter.Ok && (!stashBefore.Ok || stashBefore.Output != stashAfter.Output))
            {
                await GitAsync(root, ["reset", "--hard", headBefore.Output], cancellationToken);
                var pop = await GitAsync(root, ["stash", "pop", "--index"], cancellationToken);

                return new PullOutcome(false, true, conflicts, pop.Ok
                    ? null
                    : $"the local changes are kept in the git stash ({stashAfter.Output}): git stash pop to get them back");
            }

            return new PullOutcome(false, true, conflicts,
                "the repository was left with the conflict markers (nothing was reset): resolve it by hand");
        }

        if (await RebaseInProgressAsync(root, cancellationToken))
        {
            // Ours (none was in progress before the pull): e.g. stopped by the timeout half-way.
            await GitAsync(root, ["rebase", "--abort"], cancellationToken);
        }

        return new PullOutcome(false, false, [], $"git pull --rebase failed, so the notes may be behind the remote: {pull.Output}");
    }

    private async Task<bool> RebaseInProgressAsync(string root, CancellationToken cancellationToken)
    {
        foreach (var name in new[] { "rebase-merge", "rebase-apply" })
        {
            var path = await GitAsync(root, ["rev-parse", "--git-path", name], cancellationToken);

            if (path.Ok && Directory.Exists(Path.Combine(root, path.Output)))
            {
                return true;
            }
        }

        return false;
    }

    // A merge, rebase, cherry-pick or revert someone started and didn't finish, if any.
    private async Task<string?> InProgressAsync(string root, CancellationToken cancellationToken)
    {
        if (await RebaseInProgressAsync(root, cancellationToken))
        {
            return "(a rebase in progress)";
        }

        foreach (var head in new[] { "MERGE_HEAD", "CHERRY_PICK_HEAD", "REVERT_HEAD" })
        {
            if ((await GitAsync(root, ["rev-parse", "-q", "--verify", head], cancellationToken)).Ok)
            {
                return $"(a {head.Split('_')[0].ToLowerInvariant()} in progress)";
            }
        }

        return null;
    }

    /// <summary>
    /// The rule for every read: pull first (throttled by SyncInterval, short timeout), best effort, then run the read itself
    /// while still holding the write lock, so no pull, rebase or write can change the checkout under it. Never fails the
    /// read because of the sync: whatever happens, the local content is served and the outcome is in the answer. The sync
    /// info is null when git is off. If the lock can't be had within ReadSyncTimeout, the read runs unlocked with a warning.
    /// </summary>
    private async Task<(T Value, NoteSyncInfo? Sync)> ReadSyncedAsync<T>(string root, Func<Task<T>> read, CancellationToken cancellationToken)
    {
        if (!options.Git)
        {
            return (await read(), null);
        }

        var locked = false;
        NoteSyncInfo? sync;

        try
        {
            // Reads wait for a write in progress (file + git), so they never see a half-done commit; but not longer than a
            // read's pull may take: past that the local content is served, with a warning.
            locked = await _writeLock.WaitAsync(options.ReadSyncTimeout, cancellationToken);

            if (!locked)
            {
                sync = await InfoAsync(root, false, "not synced: another write or sync of the notes is still running; content may be stale", cancellationToken);
            }
            else if (Throttled())
            {
                sync = await InfoAsync(root, false, null, cancellationToken);
            }
            else
            {
                var pulled = await PullAsync(root, cancellationToken, options.ReadSyncTimeout);
                var warning = pulled.Conflict
                    ? $"not synced: the remote conflicts with local changes in {string.Join(", ", pulled.ConflictFiles)} (pull aborted, nothing lost{(pulled.Warning is null ? "" : "; " + pulled.Warning)}); content may be stale"
                    : pulled.SkipReason is not null ? $"not synced: {pulled.SkipReason}; content may be stale"
                    : pulled.Pulled ? null
                    : $"not synced: {pulled.Warning}; content may be stale";

                sync = await InfoAsync(root, pulled.Pulled, warning, cancellationToken);
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            sync = new NoteSyncInfo(false, LastPull(), null, null, "not synced: the sync was cancelled; content may be stale");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            sync = new NoteSyncInfo(false, LastPull(), null, null, $"not synced: {exception.Message}; content may be stale");
        }
        catch
        {
            if (locked)
            {
                _writeLock.Release();
            }

            throw;
        }

        try
        {
            return (await read(), sync);
        }
        finally
        {
            if (locked)
            {
                _writeLock.Release();
            }
        }
    }

    private bool Throttled() =>
        options.SyncInterval > TimeSpan.Zero && LastPull() is { } at && DateTimeOffset.UtcNow - at < options.SyncInterval;

    private DateTimeOffset? LastPull()
    {
        var ticks = Interlocked.Read(ref _lastPullTicks);
        return ticks == 0 ? null : new DateTimeOffset(ticks, TimeSpan.Zero);
    }

    private async Task<NoteSyncInfo> InfoAsync(string root, bool pulled, string? warning, CancellationToken cancellationToken)
    {
        int? ahead = null;
        int? behind = null;
        var counts = await GitAsync(root, ["rev-list", "--left-right", "--count", "HEAD...@{u}"], cancellationToken);
        var parts = counts.Ok ? counts.Output.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) : [];

        if (parts.Length == 2 && int.TryParse(parts[0], out var a) && int.TryParse(parts[1], out var b))
        {
            ahead = a;
            behind = b;
        }

        return new NoteSyncInfo(pulled, LastPull(), behind, ahead, warning);
    }

    private async Task<List<string>> UnmergedAsync(string root, CancellationToken cancellationToken)
    {
        var unmerged = await GitAsync(root, ["diff", "--name-only", "--diff-filter=U"], cancellationToken);
        return unmerged.Ok ? Lines(unmerged.Output) : [];
    }

    private async Task<NoteSyncReport> ReportAsync(
        string root, string action, bool succeeded, string? message, IReadOnlyList<string> conflicts, List<string> warnings, CancellationToken cancellationToken)
    {
        var branch = await GitAsync(root, ["rev-parse", "--abbrev-ref", "HEAD"], cancellationToken);
        var upstream = await GitAsync(root, ["rev-parse", "--abbrev-ref", "--symbolic-full-name", "@{u}"], cancellationToken);
        int? ahead = null;
        int? behind = null;

        if (upstream.Ok)
        {
            var counts = await GitAsync(root, ["rev-list", "--left-right", "--count", "HEAD...@{u}"], cancellationToken);
            var parts = counts.Ok ? counts.Output.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) : [];

            if (parts.Length == 2 && int.TryParse(parts[0], out var a) && int.TryParse(parts[1], out var b))
            {
                ahead = a;
                behind = b;
            }
        }

        var status = await GitAsync(root, ["status", "--porcelain"], cancellationToken);
        var dirty = status.Ok ? Lines(status.Output) : [];

        return new NoteSyncReport(action, succeeded, branch.Ok ? branch.Output : null, upstream.Ok ? upstream.Output : null, ahead, behind, dirty, conflicts, message, warnings);
    }

    private async Task<Result<NoteSyncReport>?> NotARepositoryAsync(string root, CancellationToken cancellationToken)
    {
        var inside = await GitAsync(root, ["rev-parse", "--is-inside-work-tree"], cancellationToken);
        return inside.Ok ? null : Result.Fail<NoteSyncReport>(new NotesUnavailableError($"The notes folder isn't inside a git repository ({inside.Output})."));
    }

    private string? SyncRoot(bool requireWrite, out Result<NoteSyncReport>? unavailable)
    {
        unavailable = null;

        if (Root() is not { } root)
        {
            unavailable = NotConfigured<NoteSyncReport>();
            return null;
        }

        if (!options.Git)
        {
            unavailable = Result.Fail<NoteSyncReport>(new NotesUnavailableError("Syncing the notes needs git: set MCPFM_NOTES_GIT=true on the API (the notes folder must be a clone with a remote)."));
            return null;
        }

        if (requireWrite && !options.Write)
        {
            unavailable = Result.Fail<NoteSyncReport>(new NotesUnavailableError("Pull and push change the notes, and writing career notes is switched off (MCPFM_NOTES_WRITE=false). Status still works."));
            return null;
        }

        return root;
    }

    private async Task<NoteGit.Outcome> GitAsync(string root, IEnumerable<string> arguments, CancellationToken cancellationToken, TimeSpan? timeout = null)
    {
        var outcome = await NoteGit.RunAsync(root, arguments, timeout ?? options.GitTimeout, cancellationToken, options.GitSshCommand);

        // A remote URL can carry a token (https://user:token@host/...): git echoes it in errors. Never pass it on.
        return outcome with { Output = Credentials().Replace(outcome.Output, "$1***@") };
    }

    private static List<string> Lines(string text) => text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    [GeneratedRegex(@"(\w+://)[^/\s@]+@")]
    private static partial Regex Credentials();
}
