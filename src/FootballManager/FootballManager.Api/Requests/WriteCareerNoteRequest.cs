using FootballManager.Application.CareerNotes;

namespace FootballManager.Api.Requests;

public class WriteCareerNoteRequest
{
    /// <summary>The save's folder name (the save's name in the game).</summary>
    public string Save { get; set; } = string.Empty;

    /// <summary>The season folder (e.g. 2028). Leave out for a file at the save's level (INDICE, alvos-permanentes).</summary>
    public string? Season { get; set; }

    /// <summary>The note's file name without .md. Default INDICE.</summary>
    public string? Topic { get; set; }

    /// <summary>Replace (the whole file), Append (at the end) or Section (one "## " section).</summary>
    public NoteWriteMode Mode { get; set; } = NoteWriteMode.Replace;

    /// <summary>With mode Section: the heading text of the section to replace.</summary>
    public string? Section { get; set; }

    public string Content { get; set; } = string.Empty;

    /// <summary>True only shows the diff; nothing is written or committed.</summary>
    public bool DryRun { get; set; }
}
