using FootballManager.Application.CareerNotes;
using FootballManager.Application.ResultErrors;
using FluentResults;

namespace FootballManager.Tests;

public sealed class NotesFolder : IDisposable
{
    public string Root { get; } = Path.Combine(Path.GetTempPath(), "mcpfm-notes-" + Guid.NewGuid().ToString("N"));

    public NotesFolder()
    {
        Directory.CreateDirectory(Root);
    }

    public string Combine(params string[] parts) => Path.Combine([Root, .. parts]);

    public void Dispose()
    {
        try
        {
            // Git's object files are read-only on Windows.
            foreach (var file in Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(Root, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Best effort.
        }
    }
}

public class CareerNotesTests : IDisposable
{
    private readonly NotesFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    private CareerNotesService Service(bool write = true, string? path = "root") =>
        new(new CareerNotesOptions { Path = path == "root" ? _folder.Root : path, Write = write });

    private static NoteWriteCommand Write(string content, NoteWriteMode mode = NoteWriteMode.Replace, string topic = "diario-de-jogos",
        string? section = null, bool dryRun = false, string save = "Ituano", string? season = "2028") =>
        new(save, season, topic, mode, content, section, dryRun);

    private static void AssertValidation(IResultBase result, string property)
    {
        Assert.True(result.IsFailed);
        Assert.Contains(result.Errors.OfType<ValidationError>(), e => e.PropertyName == property);
    }

    [Theory]
    [InlineData("..")]
    [InlineData("../x")]
    [InlineData("..\\x")]
    [InlineData("a/b")]
    [InlineData("a\\b")]
    [InlineData("C:\\Windows\\x")]
    [InlineData("/etc/passwd")]
    [InlineData("\\\\server\\share")]
    [InlineData(".git")]
    [InlineData("a..b")]
    [InlineData("CON")]
    [InlineData("name.")]
    [InlineData("name. ")]
    [InlineData("x.md:stream")]
    [InlineData("x:stream")]
    [InlineData("\uFF0E\uFF0E")]
    [InlineData("a\uFF0Fb")]
    [InlineData("SAVE~1")]
    [InlineData("CON .x")]
    [InlineData("nul.txt")]
    [InlineData("COM\u00B9")]
    [InlineData("LPT0")]
    [InlineData("a\u2215b")]
    [InlineData("a\u0000b")]
    public async Task A_topic_that_could_leave_the_root_is_refused(string topic)
    {
        var service = Service();

        AssertValidation(await service.WriteAsync(Write("x", topic: topic)), "topic");
        AssertValidation(await service.ReadAsync("Ituano", "2028", topic), "topic");
        Assert.Empty(Directory.GetFiles(Path.GetTempPath(), "x.md"));
    }

    [Theory]
    [InlineData("..", "2028")]
    [InlineData("Ituano", "../..")]
    [InlineData("a/b", "2028")]
    [InlineData("C:\\x", "2028")]
    [InlineData("/abs", "2028")]
    public async Task A_save_or_season_that_could_leave_the_root_is_refused(string save, string season)
    {
        var result = await Service().WriteAsync(Write("x", save: save, season: season));

        Assert.True(result.IsFailed);
        Assert.IsType<ValidationError>(result.Errors[0]);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_folder.Root));
    }

    [Fact]
    public async Task A_topic_with_the_md_extension_means_the_same_file()
    {
        var service = Service();
        await service.WriteAsync(Write("hello\n", topic: "plantel.md"));

        var read = await service.ReadAsync("Ituano", "2028", "plantel");

        Assert.Equal("hello\n", read.Value.Content);
        Assert.Equal("Ituano/2028/plantel.md", read.Value.Path);
    }

    [Fact]
    public async Task A_symlink_inside_the_root_is_not_followed()
    {
        var outside = new NotesFolder();
        using var _ = outside;
        Directory.CreateDirectory(_folder.Combine("Ituano"));

        try
        {
            Directory.CreateSymbolicLink(_folder.Combine("Ituano", "2028"), outside.Root);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            return; // No permission to create symlinks here (Windows without developer mode): nothing to test.
        }

        var write = await Service().WriteAsync(Write("x"));
        var read = await Service().ReadAsync("Ituano", "2028", "diario-de-jogos");

        AssertValidation(write, "path");
        AssertValidation(read, "path");
        Assert.Empty(Directory.EnumerateFileSystemEntries(outside.Root));
    }

    [Fact]
    public async Task A_junction_inside_the_root_is_not_followed()
    {
        // Junctions need no privilege on Windows, so this runs where the symlink tests may not.
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var outside = new NotesFolder();
        using var _ = outside;
        Directory.CreateDirectory(_folder.Combine("Ituano"));
        var info = new System.Diagnostics.ProcessStartInfo("cmd.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        info.ArgumentList.Add("/c");
        info.ArgumentList.Add("mklink");
        info.ArgumentList.Add("/J");
        info.ArgumentList.Add(_folder.Combine("Ituano", "2028"));
        info.ArgumentList.Add(outside.Root);
        using (var process = System.Diagnostics.Process.Start(info)!)
        {
            process.StandardOutput.ReadToEnd();
            process.WaitForExit();
        }

        if (!Directory.Exists(_folder.Combine("Ituano", "2028")))
        {
            return;
        }

        AssertValidation(await Service().WriteAsync(Write("x")), "path");
        AssertValidation(await Service().ReadAsync("Ituano", "2028", "diario-de-jogos"), "path");
        Assert.Empty(Directory.EnumerateFileSystemEntries(outside.Root));
        var listing = await Service().ListAsync("Ituano", null);
        Assert.Empty(listing.Value.Saves.Single().Seasons);
        Directory.Delete(_folder.Combine("Ituano", "2028"));
    }

    [Fact]
    public async Task A_file_planted_at_the_old_temporary_name_is_neither_followed_nor_overwritten()
    {
        Directory.CreateDirectory(_folder.Combine("Ituano", "2028"));
        var planted = _folder.Combine("Ituano", "2028", "diario-de-jogos.md.mcpfm-tmp");
        File.WriteAllText(planted, "planted");

        var result = await Service().WriteAsync(Write("x\n"));

        Assert.True(result.IsSuccess);
        Assert.Equal("planted", File.ReadAllText(planted));
        Assert.Equal("x\n", File.ReadAllText(_folder.Combine("Ituano", "2028", "diario-de-jogos.md")));
        Assert.DoesNotContain(Directory.EnumerateFiles(_folder.Combine("Ituano", "2028")), f => f.Contains(".mcpfm-tmp", StringComparison.Ordinal) && f != planted);
    }

    [Theory]
    [InlineData("Defesa\n## Outra")]
    [InlineData("Defesa\r")]
    public async Task A_section_with_a_line_break_is_refused(string section)
    {
        AssertValidation(await Service().WriteAsync(Write("x", NoteWriteMode.Section, section: section)), "section");
    }

    [Fact]
    public async Task A_folder_the_API_cant_write_is_an_unavailable_error_not_an_exception()
    {
        Directory.CreateDirectory(_folder.Combine("Ituano", "2028"));
        var path = _folder.Combine("Ituano", "2028", "diario-de-jogos.md");
        File.WriteAllText(path, "old\n");

        // An exclusive handle makes the rename fail, as an editor or antivirus holding the file would.
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            if (!OperatingSystem.IsWindows())
            {
                return;
            }

            var result = await Service().WriteAsync(Write("new\n"));

            Assert.True(result.IsFailed);
            Assert.IsType<NotesUnavailableError>(result.Errors[0]);
        }

        Assert.Equal("old\n", File.ReadAllText(path));
        Assert.Single(Directory.EnumerateFiles(_folder.Combine("Ituano", "2028")));
    }

    [Fact]
    public async Task A_symlinked_file_is_not_followed()
    {
        var outside = new NotesFolder();
        using var _ = outside;
        File.WriteAllText(Path.Combine(outside.Root, "secret.md"), "secret");
        Directory.CreateDirectory(_folder.Combine("Ituano", "2028"));

        try
        {
            File.CreateSymbolicLink(_folder.Combine("Ituano", "2028", "plantel.md"), Path.Combine(outside.Root, "secret.md"));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            return;
        }

        AssertValidation(await Service().ReadAsync("Ituano", "2028", "plantel"), "path");
        AssertValidation(await Service().WriteAsync(Write("x", topic: "plantel")), "path");
        Assert.Equal("secret", File.ReadAllText(Path.Combine(outside.Root, "secret.md")));
    }

    [Fact]
    public async Task Replace_creates_the_file_as_UTF8_without_BOM_and_replaces_it_next_time()
    {
        var service = Service();

        var first = await service.WriteAsync(Write("Atualizado: 2028-03-01\nCafé ção\n"));
        var second = await service.WriteAsync(Write("novo\n"));

        Assert.True(first.Value.Created);
        Assert.False(second.Value.Created);
        var bytes = File.ReadAllBytes(_folder.Combine("Ituano", "2028", "diario-de-jogos.md"));
        Assert.NotEqual(0xEF, bytes[0]);
        Assert.Equal("novo\n", System.Text.Encoding.UTF8.GetString(bytes));
    }

    [Fact]
    public async Task A_file_with_a_BOM_is_read_without_it_and_written_back_without_it()
    {
        Directory.CreateDirectory(_folder.Combine("Ituano", "2028"));
        var path = _folder.Combine("Ituano", "2028", "plantel.md");
        File.WriteAllText(path, "# Plantel\n", new System.Text.UTF8Encoding(true));
        var service = Service();

        Assert.Equal("# Plantel\n", (await service.ReadAsync("Ituano", "2028", "plantel")).Value.Content);

        await service.WriteAsync(Write("linha", NoteWriteMode.Append, "plantel"));
        Assert.NotEqual(0xEF, File.ReadAllBytes(path)[0]);
    }

    [Fact]
    public async Task Append_adds_to_the_end_with_a_blank_line_between()
    {
        var service = Service();
        await service.WriteAsync(Write("# Diario\n\nJogo 1\n"));

        var result = await service.WriteAsync(Write("Jogo 2\n", NoteWriteMode.Append));

        Assert.Equal("# Diario\n\nJogo 1\n\nJogo 2\n", File.ReadAllText(_folder.Combine("Ituano", "2028", "diario-de-jogos.md")));
        Assert.True(result.Value.Written);
    }

    [Fact]
    public async Task Append_to_a_missing_file_creates_it()
    {
        var result = await Service().WriteAsync(Write("primeiro\n", NoteWriteMode.Append));

        Assert.True(result.Value.Created);
        Assert.Equal("primeiro\n", File.ReadAllText(_folder.Combine("Ituano", "2028", "diario-de-jogos.md")));
    }

    private const string Plantel = "# Plantel\n\n## Goleiros\n\nA\nB\n\n## Defesa\n\n```\n## nao e secao\n```\nC\n\n## Ataque\n\nD\n";

    [Fact]
    public async Task Section_replaces_only_that_section()
    {
        var service = Service();
        await service.WriteAsync(Write(Plantel, topic: "plantel"));

        var result = await service.WriteAsync(Write("Novo C\n", NoteWriteMode.Section, "plantel", section: "Defesa"));

        Assert.False(result.Value.SectionCreated);
        Assert.Equal("# Plantel\n\n## Goleiros\n\nA\nB\n\n## Defesa\n\nNovo C\n\n## Ataque\n\nD\n",
            File.ReadAllText(_folder.Combine("Ituano", "2028", "plantel.md")));
    }

    [Fact]
    public async Task A_longer_tilde_fence_is_not_closed_by_a_backtick_line_inside_it()
    {
        var service = Service();
        await service.WriteAsync(Write("## Alvo\n\n~~~~\n```\n~~~~\n\n## Manter\n\nmust survive\n", topic: "plantel"));

        await service.WriteAsync(Write("Novo\n", NoteWriteMode.Section, "plantel", section: "Alvo"));

        Assert.Equal("## Alvo\n\nNovo\n\n## Manter\n\nmust survive\n",
            File.ReadAllText(_folder.Combine("Ituano", "2028", "plantel.md")));
    }

    [Theory]
    [InlineData("## Defesa")]
    [InlineData("defesa")]
    [InlineData("  ##   DEFESA ")]
    public async Task The_section_heading_matches_with_or_without_hashes_and_case(string section)
    {
        var service = Service();
        await service.WriteAsync(Write(Plantel, topic: "plantel"));

        var result = await service.WriteAsync(Write("x\n", NoteWriteMode.Section, "plantel", section: section));

        Assert.False(result.Value.SectionCreated);
        Assert.Contains("## Defesa\n\nx\n\n## Ataque", File.ReadAllText(_folder.Combine("Ituano", "2028", "plantel.md")));
    }

    [Fact]
    public async Task The_last_section_is_replaced_to_the_end_of_the_file()
    {
        var service = Service();
        await service.WriteAsync(Write(Plantel, topic: "plantel"));

        await service.WriteAsync(Write("Z\n", NoteWriteMode.Section, "plantel", section: "Ataque"));

        Assert.EndsWith("## Ataque\n\nZ\n", File.ReadAllText(_folder.Combine("Ituano", "2028", "plantel.md")));
    }

    [Fact]
    public async Task A_missing_section_is_added_at_the_end()
    {
        var service = Service();
        await service.WriteAsync(Write("# Plantel\n\n## A\n\nx\n", topic: "plantel"));

        var result = await service.WriteAsync(Write("lesionados\n", NoteWriteMode.Section, "plantel", section: "Lesoes"));

        Assert.True(result.Value.SectionCreated);
        Assert.Equal("# Plantel\n\n## A\n\nx\n\n## Lesoes\n\nlesionados\n", File.ReadAllText(_folder.Combine("Ituano", "2028", "plantel.md")));
    }

    [Fact]
    public async Task Section_mode_needs_a_section()
    {
        AssertValidation(await Service().WriteAsync(Write("x", NoteWriteMode.Section)), "section");
    }

    [Fact]
    public async Task A_files_CRLF_line_endings_are_kept()
    {
        Directory.CreateDirectory(_folder.Combine("Ituano", "2028"));
        var path = _folder.Combine("Ituano", "2028", "plantel.md");
        File.WriteAllText(path, "# P\r\n\r\n## A\r\n\r\nx\r\n");

        await Service().WriteAsync(Write("y\n", NoteWriteMode.Section, "plantel", section: "A"));

        Assert.Equal("# P\r\n\r\n## A\r\n\r\ny\r\n", File.ReadAllText(path));
    }

    [Fact]
    public async Task A_dry_run_shows_the_diff_and_writes_nothing()
    {
        var service = Service();
        await service.WriteAsync(Write("a\nb\nc\n", topic: "plantel"));
        var path = _folder.Combine("Ituano", "2028", "plantel.md");

        var result = await service.WriteAsync(Write("a\nB\nc\nd\n", topic: "plantel", dryRun: true));

        Assert.True(result.Value.DryRun);
        Assert.False(result.Value.Written);
        Assert.True(result.Value.Changed);
        Assert.Equal("a\nb\nc\n", File.ReadAllText(path));
        Assert.Contains("--- a/Ituano/2028/plantel.md", result.Value.Diff);
        Assert.Contains("+++ b/Ituano/2028/plantel.md", result.Value.Diff);
        Assert.Contains("-b\n+B\n c\n+d", result.Value.Diff);
    }

    [Fact]
    public async Task A_dry_run_of_a_new_file_diffs_against_nothing_and_creates_no_folder()
    {
        var result = await Service().WriteAsync(Write("a\n", dryRun: true));

        Assert.Contains("--- /dev/null", result.Value.Diff);
        Assert.Contains("+a", result.Value.Diff);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_folder.Root));
    }

    [Fact]
    public async Task Writing_the_same_text_changes_nothing()
    {
        var service = Service();
        await service.WriteAsync(Write("a\n"));

        var result = await service.WriteAsync(Write("a\n"));

        Assert.False(result.Value.Changed);
        Assert.False(result.Value.Written);
        Assert.Equal(string.Empty, result.Value.Diff);
    }

    [Fact]
    public async Task A_file_over_the_size_limit_is_refused_and_nothing_is_written()
    {
        var big = new string('x', CareerNotesOptions.MaxFileBytes + 1);

        AssertValidation(await Service().WriteAsync(Write(big)), "content");
        Assert.Empty(Directory.EnumerateFileSystemEntries(_folder.Root));
    }

    [Fact]
    public async Task The_limit_counts_the_whole_file_after_an_append()
    {
        var service = Service();
        await service.WriteAsync(Write(new string('x', CareerNotesOptions.MaxFileBytes - 10)));

        AssertValidation(await service.WriteAsync(Write(new string('y', 100), NoteWriteMode.Append)), "content");
    }

    [Fact]
    public async Task Without_a_configured_folder_every_tool_says_so()
    {
        var service = Service(path: null);

        Assert.True((await service.ListAsync(null, null)).HasError<NotesUnavailableError>());
        Assert.True((await service.ReadAsync("Ituano", "2028", null)).HasError<NotesUnavailableError>());
        Assert.True((await service.WriteAsync(Write("x"))).HasError<NotesUnavailableError>());
    }

    [Fact]
    public async Task With_writing_switched_off_a_write_is_refused_but_a_dry_run_and_reads_work()
    {
        var writable = Service();
        await writable.WriteAsync(Write("a\n"));
        var service = Service(write: false);

        Assert.True((await service.WriteAsync(Write("b\n"))).HasError<NotesUnavailableError>());
        Assert.True((await service.WriteAsync(Write("b\n", dryRun: true))).IsSuccess);
        Assert.Equal("a\n", (await service.ReadAsync("Ituano", "2028", "diario-de-jogos")).Value.Content);
        Assert.Equal("a\n", File.ReadAllText(_folder.Combine("Ituano", "2028", "diario-de-jogos.md")));
    }

    [Fact]
    public async Task Reading_a_missing_note_says_what_exists()
    {
        var service = Service();
        await service.WriteAsync(Write("a\n", topic: "plantel"));

        var result = await service.ReadAsync("Ituano", "2028", null);

        Assert.True(result.HasError<EntityDoesNotExistError>());
        Assert.Contains("plantel", result.Errors[0].Message);
    }

    [Fact]
    public async Task The_default_topic_is_the_INDICE_and_a_save_level_file_has_no_season()
    {
        var service = Service();
        await service.WriteAsync(Write("# Save\n", topic: "INDICE", season: null));
        await service.WriteAsync(Write("# 2028\n", topic: "INDICE"));

        Assert.Equal("# Save\n", (await service.ReadAsync("Ituano", null, null)).Value.Content);
        Assert.Equal("# 2028\n", (await service.ReadAsync("Ituano", "2028", null)).Value.Content);
        Assert.Equal("Ituano/INDICE.md", (await service.ReadAsync("Ituano", null, null)).Value.Path);
    }

    [Fact]
    public async Task Listing_shows_saves_seasons_and_only_md_files_and_skips_hidden_folders()
    {
        var service = Service();
        await service.WriteAsync(Write("a\n", topic: "plantel"));
        await service.WriteAsync(Write("b\n", topic: "INDICE", season: null));
        await service.WriteAsync(Write("c\n", topic: "mercado", season: "2029"));
        File.WriteAllText(_folder.Combine("Ituano", "2028", "notes.txt"), "no");
        File.WriteAllText(_folder.Combine("README.md"), "root file");
        Directory.CreateDirectory(_folder.Combine(".git"));

        var all = (await service.ListAsync(null, null)).Value;
        var one = (await service.ListAsync("Ituano", "2029")).Value;

        var save = Assert.Single(all.Saves);
        Assert.Equal("Ituano", save.Save);
        Assert.Equal(["INDICE"], save.Files.Select(f => f.Name));
        Assert.Equal(["2028", "2029"], save.Seasons.Select(s => s.Season));
        Assert.Equal(["plantel"], save.Seasons[0].Files.Select(f => f.Name));
        Assert.Equal(2, save.Seasons[0].Files[0].SizeBytes);
        Assert.Equal(["2029"], one.Saves[0].Seasons.Select(s => s.Season));
        Assert.Empty(one.Saves[0].Files);
    }

    [Fact]
    public async Task Listing_an_unknown_save_is_not_found_and_names_the_known_ones()
    {
        var service = Service();
        await service.WriteAsync(Write("a\n"));

        var result = await service.ListAsync("Outro", null);

        Assert.True(result.HasError<EntityDoesNotExistError>());
        Assert.Contains("Ituano", result.Errors[0].Message);
    }

    [Fact]
    public async Task Listing_an_empty_folder_gives_no_saves()
    {
        Assert.Empty((await Service().ListAsync(null, null)).Value.Saves);
    }
}
