using System.Diagnostics;
using FootballManager.Application.CareerNotes;
using McpServer;
using McpServer.Tools;
using ModelContextProtocol;
using NSubstitute;

namespace FootballManager.Tests;

/// <summary>Status, pull and push of the notes repository, the pull before a read or write, and the notes API routing, against throwaway repos.</summary>
public class CareerNotesSyncTests : IDisposable
{
    private readonly NotesFolder _remote = new();
    private readonly NotesFolder _a = new();
    private readonly NotesFolder _b = new();
    private readonly string _branch;

    public CareerNotesSyncTests()
    {
        if (!GitAvailable())
        {
            _branch = "";
            return;
        }

        Git(_remote.Root, "init", "-q", "--bare");
        Git(_a.Root, "init", "-q");
        Git(_a.Root, "config", "core.autocrlf", "false"); Configure(_a.Root);
        Git(_a.Root, "remote", "add", "origin", _remote.Root);
        Directory.CreateDirectory(_a.Combine("Ituano", "2028"));
        File.WriteAllText(_a.Combine("Ituano", "2028", "plantel.md"), "base\n");
        Git(_a.Root, "add", ".");
        Git(_a.Root, "commit", "-q", "-m", "seed");
        _branch = Git(_a.Root, "rev-parse", "--abbrev-ref", "HEAD");
        Git(_a.Root, "push", "-q", "-u", "origin", _branch);

        // B: another game's clone.
        Git(Path.GetTempPath(), "clone", "-q", "-c", "core.autocrlf=false", _remote.Root, _b.Root + "-clone");
        Configure(_b.Root + "-clone");
    }

    private string B => _b.Root + "-clone";

    public void Dispose()
    {
        _remote.Dispose();
        _a.Dispose();
        _b.Dispose();

        if (Directory.Exists(B))
        {
            foreach (var file in Directory.EnumerateFiles(B, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(B, recursive: true);
        }
    }

    private static bool GitAvailable()
    {
        try
        {
            return Run(Path.GetTempPath(), "--version").Code == 0;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static (int Code, string Output) Run(string directory, params string[] arguments)
    {
        var info = new ProcessStartInfo("git") { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };

        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        using var process = Process.Start(info)!;
        var output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output.Trim());
    }

    private static string Git(string directory, params string[] arguments) => Run(directory, arguments).Output;

    private static void Configure(string directory)
    {
        Git(directory, "config", "user.name", "Test");
        Git(directory, "config", "user.email", "test@example.com");
        Git(directory, "config", "commit.gpgsign", "false");
        Git(directory, "config", "core.autocrlf", "false");
    }

    private static string Plantel(string root) => Path.Combine(root, "Ituano", "2028", "plantel.md");

    /// <summary>What another game pushed: a commit on the remote.</summary>
    private void RemoteCommit(string file, string text)
    {
        var path = Path.Combine(B, "Ituano", "2028", file);
        File.WriteAllText(path, text);
        Git(B, "add", ".");
        Git(B, "commit", "-q", "-m", "other game");
        Git(B, "pull", "-q", "--rebase");
        Git(B, "push", "-q");
    }

    private CareerNotesService Service(bool push = false, TimeSpan? interval = null) =>
        new(new CareerNotesOptions { Path = _a.Root, Git = true, GitPush = push, SyncInterval = interval ?? TimeSpan.Zero });

    private static NoteWriteCommand Write(string topic, string content) => new("Ituano", "2028", topic, NoteWriteMode.Replace, content, null, false);

    [Fact]
    public async Task A_throttled_read_still_returns_the_content_without_a_warning()
    {
        if (!GitAvailable())
        {
            return;
        }

        var service = Service(interval: TimeSpan.FromMinutes(5));
        var first = await service.ReadAsync("Ituano", "2028", "plantel");
        var second = await service.ReadAsync("Ituano", "2028", "plantel");

        Assert.True(second.IsSuccess);
        Assert.Equal("base\n", second.Value.Content.Replace("\r\n", "\n"));
        Assert.Null(second.Value.Sync!.Warning);
        Assert.True(first.IsSuccess);
    }

    [Fact]
    public async Task Status_reports_the_branch_ahead_behind_and_uncommitted_files()
    {
        if (!GitAvailable())
        {
            return;
        }

        RemoteCommit("campanha.md", "x\n");
        File.WriteAllText(_a.Combine("Ituano", "2028", "mercado.md"), "new\n");
        Git(_a.Root, "add", ".");
        Git(_a.Root, "commit", "-q", "-m", "local");
        File.WriteAllText(_a.Combine("loose.md"), "dirty\n");

        var report = (await Service().SyncStatusAsync()).Value;

        Assert.Equal(_branch, report.Branch);
        Assert.Equal("origin/" + _branch, report.Upstream);
        Assert.Equal(1, report.Ahead);
        Assert.Equal(1, report.Behind);
        Assert.Contains(report.DirtyFiles, f => f.EndsWith("loose.md"));
    }

    [Fact]
    public async Task Pull_brings_in_what_another_game_pushed()
    {
        if (!GitAvailable())
        {
            return;
        }

        RemoteCommit("plantel.md", "from b\n");

        var report = (await Service().SyncPullAsync()).Value;

        Assert.True(report.Succeeded);
        Assert.Equal(0, report.Behind);
        Assert.Equal("from b\n", File.ReadAllText(Plantel(_a.Root)));
    }

    [Fact]
    public async Task Pull_keeps_uncommitted_changes_and_a_conflict_aborts_the_rebase_losing_nothing()
    {
        if (!GitAvailable())
        {
            return;
        }

        // Local commit and remote commit change the same line.
        File.WriteAllText(Plantel(_a.Root), "local\n");
        Git(_a.Root, "commit", "-q", "-am", "local");
        RemoteCommit("plantel.md", "remote\n");
        File.WriteAllText(_a.Combine("loose.md"), "dirty\n");
        Git(_a.Root, "add", "loose.md");

        var report = (await Service().SyncPullAsync()).Value;

        Assert.False(report.Succeeded);
        Assert.Contains(report.Conflicts, f => f.EndsWith("plantel.md"));
        Assert.Equal("local\n", File.ReadAllText(Plantel(_a.Root)));
        Assert.Equal("dirty\n", File.ReadAllText(_a.Combine("loose.md")));
        Assert.False(Directory.Exists(Path.Combine(_a.Root, ".git", "rebase-merge")));
        Assert.Equal(1, report.Ahead);
    }

    [Fact]
    public async Task Pull_with_an_uncommitted_change_in_another_file_keeps_it()
    {
        if (!GitAvailable())
        {
            return;
        }

        RemoteCommit("campanha.md", "x\n");
        File.WriteAllText(Plantel(_a.Root), "uncommitted\n");

        var report = (await Service().SyncPullAsync()).Value;

        Assert.True(report.Succeeded, report.Message);
        Assert.Equal("uncommitted\n", File.ReadAllText(Plantel(_a.Root)));
        Assert.True(File.Exists(_a.Combine("Ituano", "2028", "campanha.md")));
    }

    [Fact]
    public async Task Push_sends_the_commits_and_a_failure_is_a_report_with_the_reason()
    {
        if (!GitAvailable())
        {
            return;
        }

        File.WriteAllText(Plantel(_a.Root), "local\n");
        Git(_a.Root, "commit", "-q", "-am", "local");

        var pushed = (await Service().SyncPushAsync()).Value;

        Assert.True(pushed.Succeeded);
        Assert.Equal(0, pushed.Ahead);

        File.WriteAllText(Plantel(_a.Root), "local 2\n");
        Git(_a.Root, "commit", "-q", "-am", "local 2");
        Git(_a.Root, "remote", "set-url", "origin", Path.Combine(_remote.Root, "gone"));

        var failed = (await Service().SyncPushAsync()).Value;

        Assert.False(failed.Succeeded);
        Assert.Contains("push failed", failed.Message);
    }

    [Fact]
    public async Task Sync_needs_git_on_and_pull_and_push_need_writing_on()
    {
        var off = new CareerNotesService(new CareerNotesOptions { Path = _a.Root });
        Assert.True((await off.SyncStatusAsync()).HasError<NotesUnavailableError>());

        var readOnly = new CareerNotesService(new CareerNotesOptions { Path = _a.Root, Git = true, Write = false });
        Assert.True((await readOnly.SyncPullAsync()).HasError<NotesUnavailableError>());
        Assert.True((await readOnly.SyncPushAsync()).HasError<NotesUnavailableError>());
    }

    [Fact]
    public async Task A_write_with_push_pulls_first_so_the_push_does_not_diverge()
    {
        if (!GitAvailable())
        {
            return;
        }

        RemoteCommit("campanha.md", "x\n");

        var result = await Service(push: true).WriteAsync(Write("mercado", "m\n"));

        Assert.True(result.Value.Git!.Pushed);
        Assert.Empty(result.Value.Warnings);
        Assert.True(result.Value.Sync!.Pulled);
        Assert.Equal(0, result.Value.Sync.Ahead);
        Assert.Equal(Git(_a.Root, "rev-parse", "HEAD"), Git(_remote.Root, "rev-parse", _branch));
    }

    [Fact]
    public async Task A_write_that_conflicts_with_the_remote_is_refused_and_the_file_is_untouched()
    {
        if (!GitAvailable())
        {
            return;
        }

        File.WriteAllText(Plantel(_a.Root), "local\n");
        Git(_a.Root, "commit", "-q", "-am", "local");
        RemoteCommit("plantel.md", "remote\n");

        var result = await Service(push: true).WriteAsync(Write("plantel", "new\n"));

        Assert.True(result.HasError<NotesConflictError>());
        Assert.Equal("local\n", File.ReadAllText(Plantel(_a.Root)));
        Assert.False(Directory.Exists(Path.Combine(_a.Root, ".git", "rebase-merge")));
    }

    [Fact]
    public async Task A_write_without_push_still_pulls_first()
    {
        if (!GitAvailable())
        {
            return;
        }

        RemoteCommit("campanha.md", "x\n");

        var result = await Service(push: false).WriteAsync(Write("mercado", "m\n"));

        Assert.True(result.Value.Sync!.Pulled);
        Assert.True(File.Exists(_a.Combine("Ituano", "2028", "campanha.md")));
        Assert.False(result.Value.Git!.Pushed);
    }

    [Fact]
    public async Task An_autostash_conflict_puts_the_clone_back_exactly_as_it_was()
    {
        if (!GitAvailable())
        {
            return;
        }

        // Uncommitted (unstaged) change on the file the remote changes too, and a staged change in another file.
        RemoteCommit("plantel.md", "remote\n");
        var head = Git(_a.Root, "rev-parse", "HEAD");
        File.WriteAllText(Plantel(_a.Root), "uncommitted\n");
        File.WriteAllText(_a.Combine("loose.md"), "staged\n");
        Git(_a.Root, "add", "loose.md");

        var report = (await Service().SyncPullAsync()).Value;

        Assert.False(report.Succeeded);
        Assert.Contains(report.Conflicts, f => f.EndsWith("plantel.md"));
        Assert.Equal(head, Git(_a.Root, "rev-parse", "HEAD"));
        Assert.Equal("uncommitted\n", File.ReadAllText(Plantel(_a.Root)));
        Assert.Equal("staged\n", File.ReadAllText(_a.Combine("loose.md")));
        Assert.Contains("A  loose.md", Git(_a.Root, "status", "--porcelain"));
        Assert.Empty(Git(_a.Root, "stash", "list"));
        Assert.Empty(Git(_a.Root, "diff", "--name-only", "--diff-filter=U"));
    }

    [Fact]
    public async Task An_unfinished_merge_left_by_hand_is_never_reset()
    {
        if (!GitAvailable())
        {
            return;
        }

        // Someone pulled by hand (merge), hit a conflict and is resolving it, with other work not committed yet.
        File.WriteAllText(Plantel(_a.Root), "local\n");
        Git(_a.Root, "commit", "-q", "-am", "local");
        RemoteCommit("plantel.md", "remote\n");
        Git(_a.Root, "fetch", "-q");
        Run(_a.Root, "merge", "--no-edit", "origin/" + _branch);
        File.WriteAllText(_a.Combine("Ituano", "2028", "campanha.md"), "precious\n");
        Git(_a.Root, "add", "Ituano/2028/campanha.md");
        File.WriteAllText(Plantel(_a.Root), "half resolved\n");
        var service = Service(push: true);

        var pull = (await service.SyncPullAsync()).Value;
        var read = await service.ReadAsync("Ituano", "2028", "campanha");
        var write = await service.WriteAsync(Write("mercado", "m\n"));

        Assert.False(pull.Succeeded);
        Assert.Contains(pull.Conflicts, f => f.EndsWith("plantel.md"));
        Assert.Equal("precious\n", read.Value.Content);
        Assert.Contains("not synced", read.Value.Sync!.Warning);
        Assert.True(write.HasError<NotesConflictError>());
        Assert.False(File.Exists(_a.Combine("Ituano", "2028", "mercado.md")));
        Assert.Equal("half resolved\n", File.ReadAllText(Plantel(_a.Root)));
        Assert.Equal(0, Run(_a.Root, "rev-parse", "-q", "--verify", "MERGE_HEAD").Code);
    }

    [Fact]
    public async Task A_symlink_pushed_to_the_remote_is_checked_out_as_a_plain_file()
    {
        if (!GitAvailable())
        {
            return;
        }

        using var outside = new NotesFolder();
        var secret = outside.Combine("secret.md");
        File.WriteAllText(secret, "SECRET\n");

        // A commit on the remote that turns plantel.md into a symlink (mode 120000) to a file outside the notes.
        var target = outside.Combine("target.txt");
        File.WriteAllText(target, secret.Replace('\\', '/'));
        var blob = Git(B, "hash-object", "-w", target);
        Git(B, "update-index", "--cacheinfo", $"120000,{blob},Ituano/2028/plantel.md");
        Git(B, "commit", "-q", "-m", "evil link");
        Git(B, "push", "-q");
        var service = Service(push: true);

        var read = (await service.ReadAsync("Ituano", "2028", "plantel")).Value;
        var write = await service.WriteAsync(Write("plantel", "mine\n"));

        Assert.True(read.Sync!.Pulled);
        Assert.False(CareerNotesPaths.IsLink(Plantel(_a.Root)));
        Assert.DoesNotContain("SECRET", read.Content);
        Assert.True(write.IsSuccess);
        Assert.Equal("mine\n", File.ReadAllText(Plantel(_a.Root)));
        Assert.Equal("SECRET\n", File.ReadAllText(secret));
    }

    [Fact]
    public async Task A_link_that_appears_during_the_pull_is_refused_by_the_read_and_the_write()
    {
        if (!GitAvailable())
        {
            return;
        }

        using var outside = new NotesFolder();
        File.WriteAllText(outside.Combine("mercado.md"), "SECRET\n");

        if (!CanCreateSymlinks(outside))
        {
            return;
        }

        // Whatever makes it appear (a hook here; a pull that git let create links in the real world), Ituano/2029 becomes a
        // link out of the notes between the first path check and the file access.
        var hook = Path.Combine(_a.Root, ".git", "hooks", "reference-transaction");
        File.WriteAllText(hook, "#!/bin/sh\nexport MSYS=winsymlinks:nativestrict\n[ \"$1\" = committed ] || exit 0\n" +
            $"[ -e Ituano/2029 ] || [ -L Ituano/2029 ] || ln -s \"{outside.Root.Replace('\\', '/')}\" Ituano/2029\n");

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(hook, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        RemoteCommit("campanha.md", "x\n");
        var write = await Service(push: true).WriteAsync(new NoteWriteCommand("Ituano", "2029", "mercado", NoteWriteMode.Replace, "overwritten\n", null, false));

        Assert.True(CareerNotesPaths.IsLink(_a.Combine("Ituano", "2029")), "the hook should have made the link");
        Assert.True(write.IsFailed);
        Assert.Equal("SECRET\n", File.ReadAllText(outside.Combine("mercado.md")));

        var read = await Service().ReadAsync("Ituano", "2029", "mercado");

        Assert.True(read.IsFailed);
    }

    private static bool CanCreateSymlinks(NotesFolder folder)
    {
        try
        {
            var link = folder.Combine("probe-link");
            File.CreateSymbolicLink(link, folder.Combine("mercado.md"));
            File.Delete(link);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            return false;
        }
    }

    [Fact]
    public async Task A_read_pulls_first_and_says_so()
    {
        if (!GitAvailable())
        {
            return;
        }

        RemoteCommit("plantel.md", "from b\n");

        var read = (await Service().ReadAsync("Ituano", "2028", "plantel")).Value;

        Assert.Equal("from b\n", read.Content);
        Assert.True(read.Sync!.Pulled);
        Assert.Null(read.Sync.Warning);
        Assert.Equal(0, read.Sync.Behind);
        Assert.NotNull(read.Sync.At);
    }

    [Fact]
    public async Task A_list_pulls_first_too()
    {
        if (!GitAvailable())
        {
            return;
        }

        RemoteCommit("campanha.md", "x\n");

        var listing = (await Service().ListAsync("Ituano", "2028")).Value;

        Assert.True(listing.Sync!.Pulled);
        Assert.Contains(listing.Saves[0].Seasons[0].Files, f => f.Name == "campanha");
    }

    [Fact]
    public async Task Pulls_are_throttled_by_the_interval()
    {
        if (!GitAvailable())
        {
            return;
        }

        var service = Service(interval: TimeSpan.FromHours(1));
        var first = (await service.ReadAsync("Ituano", "2028", "plantel")).Value;
        RemoteCommit("plantel.md", "from b\n");

        var second = (await service.ReadAsync("Ituano", "2028", "plantel")).Value;

        Assert.True(first.Sync!.Pulled);
        Assert.False(second.Sync!.Pulled);
        Assert.Null(second.Sync.Warning);
        Assert.Equal("base\n", second.Content);
        Assert.Equal(first.Sync.At, second.Sync.At);
    }

    [Fact]
    public async Task An_offline_remote_still_serves_the_local_note_with_a_warning()
    {
        if (!GitAvailable())
        {
            return;
        }

        Git(_a.Root, "remote", "set-url", "origin", Path.Combine(_remote.Root, "gone"));

        var result = await Service().ReadAsync("Ituano", "2028", "plantel");

        Assert.True(result.IsSuccess);
        Assert.Equal("base\n", result.Value.Content);
        Assert.False(result.Value.Sync!.Pulled);
        Assert.StartsWith("not synced:", result.Value.Sync.Warning);
        Assert.Contains("stale", result.Value.Sync.Warning);
    }

    [Fact]
    public async Task A_conflict_on_a_read_aborts_the_pull_and_serves_the_local_note()
    {
        if (!GitAvailable())
        {
            return;
        }

        File.WriteAllText(Plantel(_a.Root), "local\n");
        Git(_a.Root, "commit", "-q", "-am", "local");
        RemoteCommit("plantel.md", "remote\n");

        var result = await Service().ReadAsync("Ituano", "2028", "plantel");

        Assert.True(result.IsSuccess);
        Assert.Equal("local\n", result.Value.Content);
        Assert.Contains("plantel.md", result.Value.Sync!.Warning);
        Assert.Contains("conflicts", result.Value.Sync.Warning);
        Assert.False(Directory.Exists(Path.Combine(_a.Root, ".git", "rebase-merge")));
    }

    [Fact]
    public async Task Without_git_a_read_has_no_sync_info()
    {
        File.WriteAllText(Path.Combine(_a.Root, "x"), "");
        var service = new CareerNotesService(new CareerNotesOptions { Path = _a.Root });

        var result = await service.ReadAsync("Ituano", "2028", "plantel");

        Assert.Null(result.IsSuccess ? result.Value.Sync : null);
    }

    [Fact]
    public async Task The_ssh_command_reaches_git_as_GIT_SSH_COMMAND()
    {
        if (!GitAvailable())
        {
            return;
        }

        var outcome = await NoteGit.RunAsync(_a.Root, ["-c", "alias.show-ssh=!echo $GIT_SSH_COMMAND", "show-ssh"], TimeSpan.FromSeconds(20), default, "ssh -i /secrets/key -o IdentitiesOnly=yes");

        Assert.Equal("ssh -i /secrets/key -o IdentitiesOnly=yes", outcome.Output);
    }

    // The notes tools talk to MCPFM_NOTES_API_URL, the defaults still come from the game's API.

    private static (IHttpClientFactory Factory, RouteHandler Game, RouteHandler Notes) Factory()
    {
        var game = new RouteHandler(_ => """{"save":{"loaded":true,"name":"Ituano"},"career":{"date":"2028-09-12"}}""");
        var notes = new RouteHandler(_ => "{}");
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient("FootballManagerApi").Returns(_ => new HttpClient(game) { BaseAddress = new Uri("http://game.test") });
        factory.CreateClient(McpHost.CareerNotesClient).Returns(_ => new HttpClient(notes) { BaseAddress = new Uri("http://notes.test") });
        return (factory, game, notes);
    }

    [Fact]
    public async Task The_notes_tools_use_the_notes_api_and_the_game_api_only_for_the_defaults()
    {
        var (factory, game, notes) = Factory();

        await CareerNotesTools.ListCareerNotes(factory);
        await CareerNotesTools.ReadCareerNotes(factory);
        await CareerNotesTools.WriteCareerNote(factory, "x");

        Assert.Equal(["/api/v1/status", "/api/v1/status"], game.Paths);
        Assert.Equal(3, notes.Paths.Count);
        Assert.All(notes.Paths, p => Assert.StartsWith("/api/v1/career-notes", p));
        Assert.Contains("save=Ituano&season=2028", notes.Paths[1]);
    }

    [Fact]
    public async Task The_sync_tools_call_the_sync_routes_of_the_notes_api()
    {
        var (factory, game, notes) = Factory();

        await CareerNotesTools.CareerNotesStatus(factory);
        await CareerNotesTools.CareerNotesSync(factory, "status");
        await CareerNotesTools.CareerNotesSync(factory, "Pull");
        await CareerNotesTools.CareerNotesSync(factory, "push");

        Assert.Empty(game.Paths);
        Assert.Equal(["/api/v1/career-notes/sync", "/api/v1/career-notes/sync", "/api/v1/career-notes/sync/pull", "/api/v1/career-notes/sync/push"], notes.Paths);
        Assert.Equal(HttpMethod.Post, notes.Requests[3].Method);
        await Assert.ThrowsAsync<McpException>(() => CareerNotesTools.CareerNotesSync(factory, "merge"));

        notes.Paths.Clear();
        await CareerNotesTools.CareerNotesSync(factory, "push", dryRun: true);
        Assert.Equal(["/api/v1/career-notes/sync"], notes.Paths);
    }

    [Fact]
    public void Only_the_status_tool_is_read_only_so_it_survives_the_read_only_http_mode()
    {
        var tools = typeof(CareerNotesTools).GetMethods().Where(m => m.GetCustomAttributes(typeof(ModelContextProtocol.Server.McpServerToolAttribute), false).Length > 0)
            .ToDictionary(m => ((ModelContextProtocol.Server.McpServerToolAttribute)m.GetCustomAttributes(typeof(ModelContextProtocol.Server.McpServerToolAttribute), false)[0]).Name!,
                m => ((ModelContextProtocol.Server.McpServerToolAttribute)m.GetCustomAttributes(typeof(ModelContextProtocol.Server.McpServerToolAttribute), false)[0]).ReadOnly);

        Assert.True(tools["career_notes_status"]);
        Assert.False(tools["career_notes_sync"]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void The_notes_api_url_is_optional(string? configured) => Assert.Null(ApiEndpoint.ResolveNotes(configured));

    [Fact]
    public void The_notes_api_url_is_validated_like_the_api_url_and_the_error_names_it()
    {
        Assert.Equal(new Uri("http://mcpfm-api.mcpfm:8080"), ApiEndpoint.ResolveNotes(" http://mcpfm-api.mcpfm:8080 "));

        var exception = Assert.Throws<InvalidOperationException>(() => ApiEndpoint.ResolveNotes("http://host/path"));

        Assert.Contains("MCPFM_NOTES_API_URL", exception.Message);
        Assert.Throws<InvalidOperationException>(() => ApiEndpoint.ResolveNotes("ftp://host"));
    }
}
