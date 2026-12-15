using System.ComponentModel;
using System.Net.Http.Json;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace McpServer.Tools;

/// <summary>Where a note lives and how the notes are laid out, shared by the three career-notes tools.</summary>
public static class CareerNotesFormat
{
    public const string Layout = "The career notes are Markdown files, the long-term memory of each career, kept outside the game: " +
        "<save>/<season>/<topic>.md, with one file per topic (INDICE: 30-second summary plus a table of the files; campanha: " +
        "competitions, table, next matches; diario-de-jogos: result, xG and lessons of each match analysed; taticas: tactic in " +
        "use, variations, lessons; escalacao: best XI by the numbers; plantel: squad by position, numbers, morale; " +
        "contratos-e-saidas: expiring contracts, renewals, sales; mercado: signings; financas: budgets, wages, balance), plus " +
        "files at the save's level (INDICE, alvos-permanentes) that have no season. The save is the save's name in the game and " +
        "the season is the year of the game date. Every entry in a note must say the in-game date it was read at (the file's first " +
        "line gives the date of its last update), because the game is the source of truth and the notes go stale. Read only the " +
        "INDICE and the topic at hand (to line up a team: escalacao and plantel; for a transfer window: mercado, " +
        "contratos-e-saidas and financas), and update only the topic that changed. Money is written as the game shows it. ";

    public const string Defaults = "save and season default to the open save's name and the year of the game date (read with the " +
        "game running); with the game closed, or to read another career, pass them. ";

    public const string Unavailable = "Fails when the notes folder isn't configured (MCPFM_NOTES_PATH on the API).";

    public static async Task<(string Save, string? Season)> ResolveAsync(
        HttpClient http, string? save, string? season, CancellationToken cancellationToken)
    {
        // "save" (or "none") means the file at the save's level, which has no season.
        var saveLevel = season is not null && season.Trim().ToLowerInvariant() is "save" or "none" or "-";
        var needsSave = string.IsNullOrWhiteSpace(save);
        var needsSeason = !saveLevel && string.IsNullOrWhiteSpace(season);

        if (!needsSave && !needsSeason)
        {
            return (save!.Trim(), saveLevel ? null : season!.Trim());
        }

        var response = await http.GetAsync("/api/v1/status", cancellationToken);
        var body = await response.ReadContentOrError(cancellationToken);
        var (gameSave, gameYear) = ReadStatus(body);

        if (needsSave && gameSave is null)
        {
            throw new McpException("No save is open in the game, so the save can't default: pass save (the folder name under the notes folder; list_career_notes shows them).");
        }

        if (needsSeason && gameYear is null)
        {
            throw new McpException("The game's date isn't available (game closed or no save loaded), so the season can't default: pass season (e.g. 2028, or 'save' for the save-level files).");
        }

        return (needsSave ? gameSave! : save!.Trim(), saveLevel ? null : needsSeason ? gameYear!.Value.ToString() : season!.Trim());
    }

    /// <summary>The save's name and the year of the game date from a get_game_status body.</summary>
    public static (string? Save, int? Year) ReadStatus(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            string? save = null;
            int? year = null;

            if (root.TryGetProperty("save", out var s) && s.ValueKind == JsonValueKind.Object
                && s.TryGetProperty("loaded", out var loaded) && loaded.ValueKind == JsonValueKind.True
                && s.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(name.GetString()))
            {
                save = name.GetString();
            }

            if (root.TryGetProperty("career", out var career) && career.ValueKind == JsonValueKind.Object
                && career.TryGetProperty("date", out var date) && date.ValueKind == JsonValueKind.String
                && DateOnly.TryParse(date.GetString(), System.Globalization.CultureInfo.InvariantCulture, out var parsed))
            {
                year = parsed.Year;
            }

            return (save, year);
        }
        catch (JsonException)
        {
            return (null, null);
        }
    }
}

[McpServerToolType]
public static class CareerNotesTools
{
    [McpServerTool(Name = "list_career_notes", Title = "List career notes", ReadOnly = true, OpenWorld = false)]
    [Description("List the career notes (the long-term memory of each career, files outside the game): each save with its " +
                 "save-level files and each season's files, with size and last-modified date. Doesn't need the game. " +
                 "Optional save and season narrow the list. " + CareerNotesFormat.Layout + CareerNotesFormat.Unavailable)]
    public static async Task<string> ListCareerNotes(
        IHttpClientFactory httpFactory,
        [Description("Only this save (its folder name).")] string? save = null,
        [Description("Only this season of the save (e.g. 2028).")] string? season = null,
        CancellationToken cancellationToken = default)
    {
        var http = httpFactory.CreateClient("FootballManagerApi");
        var query = $"?save={Uri.EscapeDataString(save ?? "")}&season={Uri.EscapeDataString(season ?? "")}";
        var response = await http.GetAsync("/api/v1/career-notes" + query, cancellationToken);
        return await response.ReadContentOrError(cancellationToken);
    }

    [McpServerTool(Name = "read_career_notes", Title = "Read career notes", ReadOnly = true, OpenWorld = false)]
    [Description("Read one career note: the INDICE by default, or a topic (campanha, diario-de-jogos, taticas, escalacao, plantel, " +
                 "contratos-e-saidas, mercado, financas, or another .md). Read the INDICE first, then only the topic at hand. " +
                 "Returns the text with its path, size and date; the note's first line says the in-game date it was last updated, " +
                 "so compare it with the game's date before trusting it. " + CareerNotesFormat.Defaults +
                 CareerNotesFormat.Layout + CareerNotesFormat.Unavailable)]
    public static async Task<string> ReadCareerNotes(
        IHttpClientFactory httpFactory,
        [Description("The note's name without .md. Default INDICE.")] string? topic = null,
        [Description("The save's folder name. Default: the open save.")] string? save = null,
        [Description("The season (e.g. 2028), or 'save' for a file at the save's level (INDICE, alvos-permanentes). Default: the year of the game date.")] string? season = null,
        CancellationToken cancellationToken = default)
    {
        var http = httpFactory.CreateClient("FootballManagerApi");
        var (resolvedSave, resolvedSeason) = await CareerNotesFormat.ResolveAsync(http, save, season, cancellationToken);
        var query = $"?save={Uri.EscapeDataString(resolvedSave)}&season={Uri.EscapeDataString(resolvedSeason ?? "")}&topic={Uri.EscapeDataString(topic ?? "")}";
        var response = await http.GetAsync("/api/v1/career-notes/content" + query, cancellationToken);
        return await response.ReadContentOrError(cancellationToken);
    }

    [McpServerTool(Name = "write_career_note", Title = "Write career note", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description("Write a career note (a file outside the game; the game isn't touched). mode: Replace (default) rewrites the " +
                 "whole file; Append adds the content at the end (for a new entry in diario-de-jogos, say); Section replaces one " +
                 "'## ' section (give its heading in section, and the content is its body; the section is added at the end when the " +
                 "file has none) and leaves the rest alone, which is the safest way to update one part of a note. Prefer Append and " +
                 "Section to Replace, and read the note first. Always date what you write with the in-game date it was read at, and " +
                 "update the date at the top of the file when you change it. Use dryRun=true first to see the diff without writing; the " +
                 "report also gives the written path, size and, with git on (MCPFM_NOTES_GIT), whether the write was committed " +
                 "(message 'notes(<save>/<season>): <topic> via MCPFM') and pushed; a git failure is a warning, the file stays " +
                 "written. A file is UTF-8 without BOM, at most 256 KB, and only .md files inside the notes folder are accepted " +
                 "(no folders, '..' or absolute paths in names). Fails when writing is switched off (MCPFM_NOTES_WRITE=false). " +
                 CareerNotesFormat.Defaults + CareerNotesFormat.Layout + CareerNotesFormat.Unavailable)]
    public static async Task<string> WriteCareerNote(
        IHttpClientFactory httpFactory,
        [Description("The text to write: the whole file (Replace), the new entry (Append) or the section's body (Section).")] string content,
        [Description("The note's name without .md. Default INDICE.")] string? topic = null,
        [Description("Replace (default), Append or Section.")] string mode = "Replace",
        [Description("With mode Section: the section's heading text (with or without '## '), e.g. 'Lesões'.")] string? section = null,
        [Description("The save's folder name. Default: the open save.")] string? save = null,
        [Description("The season (e.g. 2028), or 'save' for a file at the save's level. Default: the year of the game date.")] string? season = null,
        [Description("True only returns the diff and writes nothing. Default false.")] bool dryRun = false,
        CancellationToken cancellationToken = default)
    {
        var http = httpFactory.CreateClient("FootballManagerApi");
        var (resolvedSave, resolvedSeason) = await CareerNotesFormat.ResolveAsync(http, save, season, cancellationToken);

        var response = await http.PostAsJsonAsync(
            "/api/v1/career-notes",
            new { save = resolvedSave, season = resolvedSeason, topic, mode, section, content, dryRun },
            cancellationToken);

        return await response.ReadContentOrError(cancellationToken);
    }
}
