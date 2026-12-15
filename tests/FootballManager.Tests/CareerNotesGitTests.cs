using System.Diagnostics;
using FootballManager.Application.CareerNotes;

namespace FootballManager.Tests;

/// <summary>The optional git commit and push of a note write, against throwaway repositories. Without git on the PATH they pass without checking.</summary>
public class CareerNotesGitTests : IDisposable
{
    private readonly NotesFolder _repo = new();
    private readonly NotesFolder _remote = new();

    public void Dispose()
    {
        _repo.Dispose();
        _remote.Dispose();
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

    private void InitRepo(string directory)
    {
        Run(directory, "init", "-q");
        Run(directory, "config", "user.name", "Test");
        Run(directory, "config", "user.email", "test@example.com");
        Run(directory, "config", "commit.gpgsign", "false");
    }

    private static NoteWriteCommand Command(string content, bool dryRun = false) =>
        new("Ituano", "2028", "plantel", NoteWriteMode.Replace, content, null, dryRun);

    [Fact]
    public async Task A_write_is_committed_with_the_save_season_and_topic_in_the_message()
    {
        if (!GitAvailable())
        {
            return;
        }

        InitRepo(_repo.Root);
        File.WriteAllText(_repo.Combine("outro.txt"), "untouched");
        Run(_repo.Root, "add", "outro.txt");
        var service = new CareerNotesService(new CareerNotesOptions { Path = _repo.Root, Git = true });

        var result = await service.WriteAsync(Command("a\n"));

        Assert.True(result.Value.Git!.Committed);
        Assert.False(result.Value.Git.Pushed);
        Assert.Empty(result.Value.Warnings);
        Assert.Equal("notes(Ituano/2028): plantel via MCPFM", Run(_repo.Root, "log", "-1", "--format=%s").Output);
        // Only the note was committed, not what was already staged.
        Assert.Equal("Ituano/2028/plantel.md", Run(_repo.Root, "show", "--name-only", "--format=", "HEAD").Output);
    }

    [Fact]
    public async Task A_dry_run_and_an_unchanged_write_commit_nothing()
    {
        if (!GitAvailable())
        {
            return;
        }

        InitRepo(_repo.Root);
        var service = new CareerNotesService(new CareerNotesOptions { Path = _repo.Root, Git = true });

        await service.WriteAsync(Command("a\n", dryRun: true));
        Assert.NotEqual(0, Run(_repo.Root, "rev-parse", "HEAD").Code);

        await service.WriteAsync(Command("a\n"));
        await service.WriteAsync(Command("a\n"));

        Assert.Equal("1", Run(_repo.Root, "rev-list", "--count", "HEAD").Output);
    }

    [Fact]
    public async Task A_folder_that_is_not_a_repository_is_a_warning_and_the_file_is_still_written()
    {
        if (!GitAvailable())
        {
            return;
        }

        // A temp folder is outside any repository.
        var service = new CareerNotesService(new CareerNotesOptions { Path = _repo.Root, Git = true });

        var result = await service.WriteAsync(Command("a\n"));

        Assert.True(result.IsSuccess);
        Assert.True(result.Value.Written);
        Assert.False(result.Value.Git!.Committed);
        Assert.Contains("git repository", Assert.Single(result.Value.Warnings));
        Assert.Equal("a\n", File.ReadAllText(_repo.Combine("Ituano", "2028", "plantel.md")));
    }

    [Fact]
    public async Task With_push_on_the_commit_reaches_the_remote()
    {
        if (!GitAvailable())
        {
            return;
        }

        Run(_remote.Root, "init", "-q", "--bare");
        InitRepo(_repo.Root);
        Run(_repo.Root, "remote", "add", "origin", _remote.Root);
        File.WriteAllText(_repo.Combine("seed.txt"), "seed");
        Run(_repo.Root, "add", "seed.txt");
        Run(_repo.Root, "commit", "-q", "-m", "seed");
        var branch = Run(_repo.Root, "rev-parse", "--abbrev-ref", "HEAD").Output;
        Run(_repo.Root, "push", "-q", "-u", "origin", branch);
        var service = new CareerNotesService(new CareerNotesOptions { Path = _repo.Root, Git = true, GitPush = true });

        var result = await service.WriteAsync(Command("a\n"));

        Assert.True(result.Value.Git!.Pushed);
        Assert.Equal("notes(Ituano/2028): plantel via MCPFM", Run(_remote.Root, "log", "-1", "--format=%s", branch).Output);
    }

    [Fact]
    public async Task A_failed_push_is_a_warning_and_the_commit_and_file_stay()
    {
        if (!GitAvailable())
        {
            return;
        }

        InitRepo(_repo.Root);
        var service = new CareerNotesService(new CareerNotesOptions { Path = _repo.Root, Git = true, GitPush = true });

        var result = await service.WriteAsync(Command("a\n"));

        Assert.True(result.IsSuccess);
        Assert.True(result.Value.Git!.Committed);
        Assert.False(result.Value.Git.Pushed);
        Assert.Contains("push failed", Assert.Single(result.Value.Warnings));
        Assert.True(File.Exists(_repo.Combine("Ituano", "2028", "plantel.md")));
    }
}
