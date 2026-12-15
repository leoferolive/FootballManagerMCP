using Asp.Versioning;
using FluentResults;
using FootballManager.Api.Extensions;
using FootballManager.Api.Requests;
using FootballManager.Application.CareerNotes;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace FootballManager.Api.Controllers;

/// <summary>
/// The career notes: Markdown files per save, season and topic, in the folder set by MCPFM_NOTES_PATH. They are
/// files, not the game: these routes don't wait for the game's turn and work with the game closed.
/// </summary>
[ApiController]
[ApiVersion(Versions.V1)]
[Route("api/v{version:apiVersion}/career-notes")]
public class CareerNotesController(ICareerNotesService notes) : ControllerBase
{
    /// <summary>The saves and seasons with notes, and each one's files (name, size, date). Optionally one save, or one season of it.</summary>
    [HttpGet]
    public async Task<Results<Ok<NotesListing>, ProblemHttpResult>> ListAsync(
        [FromQuery] string? save = null, [FromQuery] string? season = null, CancellationToken cancellationToken = default)
    {
        return Answer(await notes.ListAsync(save, season, cancellationToken));
    }

    /// <summary>One note's text. Leave the season out for a file at the save's level; the topic defaults to INDICE.</summary>
    [HttpGet("content")]
    public async Task<Results<Ok<NoteContent>, ProblemHttpResult>> ReadAsync(
        [FromQuery] string save, [FromQuery] string? season = null, [FromQuery] string? topic = null, CancellationToken cancellationToken = default)
    {
        return Answer(await notes.ReadAsync(save, season, topic, cancellationToken));
    }

    /// <summary>
    /// Writes a note: replaces the file, appends to it, or replaces one "## " section. With dryRun only the diff is
    /// returned. With git configured the write is committed (and pushed): a git failure is a warning, the file stays written.
    /// </summary>
    [HttpPost]
    public async Task<Results<Ok<NoteWriteReport>, ProblemHttpResult>> WriteAsync(
        [FromBody] WriteCareerNoteRequest request, CancellationToken cancellationToken = default)
    {
        var command = new NoteWriteCommand(request.Save, request.Season, request.Topic, request.Mode, request.Content, request.Section, request.DryRun);
        return Answer(await notes.WriteAsync(command, cancellationToken));
    }

    /// <summary>Where the notes repository stands against its remote (runs git fetch): branch, commits ahead/behind, uncommitted files.</summary>
    [HttpGet("sync")]
    public async Task<Results<Ok<NoteSyncReport>, ProblemHttpResult>> SyncStatusAsync(CancellationToken cancellationToken = default)
    {
        return Answer(await notes.SyncStatusAsync(cancellationToken));
    }

    /// <summary>git pull --rebase --autostash. On a conflict the rebase is aborted and nothing is lost: the report lists the files.</summary>
    [HttpPost("sync/pull")]
    public async Task<Results<Ok<NoteSyncReport>, ProblemHttpResult>> SyncPullAsync(CancellationToken cancellationToken = default)
    {
        return Answer(await notes.SyncPullAsync(cancellationToken));
    }

    /// <summary>git push. A rejected or failed push is reported with its reason (Succeeded false), not as an error.</summary>
    [HttpPost("sync/push")]
    public async Task<Results<Ok<NoteSyncReport>, ProblemHttpResult>> SyncPushAsync(CancellationToken cancellationToken = default)
    {
        return Answer(await notes.SyncPushAsync(cancellationToken));
    }

    private static Results<Ok<T>, ProblemHttpResult> Answer<T>(Result<T> result)
    {
        if (result.HasError<NotesConflictError>(out var conflict))
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status409Conflict, title: "Career notes conflict.", detail: conflict.First().Message);
        }

        if (result.HasError<NotesUnavailableError>(out var unavailable))
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable, title: "Career notes unavailable.", detail: unavailable.First().Message);
        }

        return result.ToGetResult<T, T>(value => value);
    }
}
