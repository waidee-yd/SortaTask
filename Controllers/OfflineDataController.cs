using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SortaTask.Data;
using SortaTask.Models;

namespace SortaTask.Controllers;

[ApiController]
[Authorize]
[Route("api/offline")]
public class OfflineDataController : ControllerBase
{
    private readonly ApplicationDbContext _context;

    public OfflineDataController(ApplicationDbContext context)
    {
        _context = context;
    }

    [HttpGet("snapshot")]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public async Task<IActionResult> Snapshot()
    {
        if (!TryGetUserId(out var userId)) return Unauthorized();

        var subjects = await _context.Subjects.Where(item => item.UserId == userId)
            .OrderBy(item => item.Name)
            .Select(item => new SubjectDto(item.SubjectId, item.Name, item.ColorTag))
            .ToListAsync();
        var notes = await _context.StudyNotes.Where(item => item.UserId == userId)
            .OrderBy(item => item.Title)
            .Select(item => new NoteDto(item.StudyNoteId, item.Title, item.Contents, item.SubjectId, item.CreatedAt, item.UpdatedAt))
            .ToListAsync();

        return Ok(new { subjects, notes });
    }

    [HttpPost("subjects/sync")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SyncSubjects([FromBody] List<SubjectChange>? changes)
    {
        if (!TryGetUserId(out var userId)) return Unauthorized();
        if (!IsValidBatch(changes, out var error)) return BadRequest(error);

        var results = new List<SyncResult>();
        foreach (var change in changes!)
        {
            if (change.ServerId is <= 0) return BadRequest("Subject IDs must be positive.");
            var subject = change.ServerId.HasValue
                ? await _context.Subjects.FirstOrDefaultAsync(item => item.SubjectId == change.ServerId && item.UserId == userId)
                : null;
            if (change.ServerId.HasValue && subject is null)
            {
                results.Add(new SyncResult(change.LocalId, Conflict: "Subject no longer exists or is not accessible."));
                continue;
            }
            if (change.Deleted)
            {
                if (subject is not null)
                {
                    var hasTasks = await _context.StudyTasks.AnyAsync(item => item.UserId == userId && item.SubjectId == subject.SubjectId);
                    var hasNotes = await _context.StudyNotes.AnyAsync(item => item.UserId == userId && item.SubjectId == subject.SubjectId);
                    if (hasTasks || hasNotes) return BadRequest("Move or delete this subject's tasks and notes before deleting it.");
                    _context.Subjects.Remove(subject);
                }
                results.Add(new SyncResult(change.LocalId, Deleted: true));
                continue;
            }

            var name = change.Name?.Trim();
            if (string.IsNullOrWhiteSpace(name) || name.Length > 100)
                return BadRequest("Subject names must be between 1 and 100 characters.");
            if (!string.IsNullOrEmpty(change.ColorTag)
                && !System.Text.RegularExpressions.Regex.IsMatch(change.ColorTag, "^#[0-9A-Fa-f]{6}$"))
                return BadRequest("Subject colors must be six-digit hexadecimal colors.");

            if (subject is null)
            {
                subject = new Subject { UserId = userId };
                _context.Subjects.Add(subject);
            }
            subject.Name = name;
            subject.ColorTag = change.ColorTag;
            results.Add(new SyncResult(change.LocalId, subject));
        }

        await _context.SaveChangesAsync();
        return Ok(new { results = results.Select(result => new { localId = result.LocalId, serverId = result.Subject?.SubjectId, deleted = result.Deleted, conflict = result.Conflict }) });
    }

    [HttpPost("notes/sync")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SyncNotes([FromBody] List<NoteChange>? changes)
    {
        if (!TryGetUserId(out var userId)) return Unauthorized();
        if (!IsValidBatch(changes, out var error)) return BadRequest(error);

        var results = new List<SyncResult>();
        foreach (var change in changes!)
        {
            if (change.ServerId is <= 0) return BadRequest("Note IDs must be positive.");
            var note = change.ServerId.HasValue
                ? await _context.StudyNotes.FirstOrDefaultAsync(item => item.StudyNoteId == change.ServerId && item.UserId == userId)
                : null;
            if (change.ServerId.HasValue && note is null)
            {
                results.Add(new SyncResult(change.LocalId, Conflict: "Note no longer exists or is not accessible."));
                continue;
            }

            if (change.Deleted)
            {
                if (note is not null) _context.StudyNotes.Remove(note);
                results.Add(new SyncResult(change.LocalId, Deleted: true));
                continue;
            }

            var title = change.Title?.Trim();
            if (string.IsNullOrWhiteSpace(title) || title.Length > 200)
                return BadRequest("Note titles must be between 1 and 200 characters.");
            if (string.IsNullOrWhiteSpace(change.Contents) || change.Contents.Length > 200000)
                return BadRequest("Note contents must be between 1 and 200,000 characters.");

            if (change.SubjectId.HasValue
                && !await _context.Subjects.AnyAsync(item => item.SubjectId == change.SubjectId && item.UserId == userId))
                return BadRequest("The selected subject is not available to this user.");

            if (note is null)
            {
                note = new StudyNote { UserId = userId };
                _context.StudyNotes.Add(note);
            }
            note.Title = title;
            note.Contents = change.Contents;
            note.SubjectId = change.SubjectId;
            results.Add(new SyncResult(change.LocalId, Note: note));
        }

        await _context.SaveChangesAsync();
        return Ok(new { results = results.Select(result => new { localId = result.LocalId, serverId = result.Note?.StudyNoteId, deleted = result.Deleted, conflict = result.Conflict }) });
    }

    private bool TryGetUserId(out int userId) => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out userId);

    private static bool IsValidBatch<T>(List<T>? changes, out string error) where T : Change
    {
        if (changes is null || changes.Count == 0 || changes.Count > 100)
        {
            error = "A sync batch must contain between 1 and 100 changes.";
            return false;
        }
        if (changes.Any(change => change.LocalId == Guid.Empty)
            || changes.Select(change => change.LocalId).Distinct().Count() != changes.Count
            || changes.Where(change => change.ServerId.HasValue).Select(change => change.ServerId).Distinct().Count() != changes.Count(change => change.ServerId.HasValue))
        {
            error = "Each change must have a unique local ID and server record ID.";
            return false;
        }
        error = string.Empty;
        return true;
    }

    public abstract class Change
    {
        public Guid LocalId { get; set; }
        public int? ServerId { get; set; }
    }

    public sealed class SubjectChange : Change
    {
        public bool Deleted { get; set; }
        public string? Name { get; set; }
        public string? ColorTag { get; set; }
    }

    public sealed class NoteChange : Change
    {
        public bool Deleted { get; set; }
        public string? Title { get; set; }
        public string? Contents { get; set; }
        public int? SubjectId { get; set; }
    }

    private sealed record SubjectDto(int Id, string Name, string? ColorTag);
    private sealed record NoteDto(int Id, string Title, string Contents, int? SubjectId, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);
    private sealed record SyncResult(Guid LocalId, Subject? Subject = null, StudyNote? Note = null, string? Conflict = null, bool Deleted = false);
}
