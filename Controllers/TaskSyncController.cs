using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SortaTask.Data;
using SortaTask.Models;

namespace SortaTask.Controllers;

[ApiController]
[Authorize]
[Route("api/tasks")]
public class TaskSyncController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly IAntiforgery _antiforgery;

    public TaskSyncController(ApplicationDbContext context, IAntiforgery antiforgery)
    {
        _context = context;
        _antiforgery = antiforgery;
    }

    [HttpGet("token")]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult GetSyncToken()
    {
        var tokens = _antiforgery.GetAndStoreTokens(HttpContext);
        Response.Headers.CacheControl = "no-store";
        return Ok(new { token = tokens.RequestToken });
    }

    [HttpGet]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public async Task<ActionResult<IReadOnlyList<SyncTaskDto>>> GetTasks()
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var tasks = await _context.StudyTasks
            .Where(task => task.UserId == userId)
            .OrderBy(task => task.DueDate)
            .Select(task => new SyncTaskDto
            {
                Id = task.StudyTaskId,
                Title = task.Title,
                Description = task.Description,
                DueDate = task.DueDate,
                Priority = task.Priority.ToString(),
                SubjectId = task.SubjectId,
                IsComplete = task.IsComplete,
                IsInbox = task.IsInbox,
                CreatedAt = task.CreatedAt
            })
            .ToListAsync();

        return Ok(tasks);
    }

    [HttpPost("sync")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Sync([FromBody] List<TaskSyncChange>? changes)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        if (changes is null || changes.Count == 0 || changes.Count > 100)
        {
            return BadRequest("A sync batch must contain between 1 and 100 changes.");
        }

        if (changes.Any(change => change.LocalId == Guid.Empty)
            || changes.Select(change => change.LocalId).Distinct().Count() != changes.Count
            || changes.Where(change => change.ServerId.HasValue).Select(change => change.ServerId).Distinct().Count()
                != changes.Count(change => change.ServerId.HasValue))
        {
            return BadRequest("Each change must have a unique local ID and server task ID.");
        }

        var results = new List<SyncResultDto>(changes.Count);
        foreach (var change in changes)
        {
            if (change.ServerId is <= 0)
            {
                return BadRequest("Server task IDs must be positive.");
            }

            StudyTask? task = null;
            if (change.ServerId.HasValue)
            {
                task = await _context.StudyTasks.FirstOrDefaultAsync(
                    item => item.StudyTaskId == change.ServerId.Value && item.UserId == userId);
                if (task is null)
                {
                    results.Add(new SyncResultDto(change.LocalId, change.ServerId, false, "Task no longer exists or is not accessible."));
                    continue;
                }
            }

            if (change.Deleted)
            {
                if (task is not null)
                {
                    _context.StudyTasks.Remove(task);
                }

                results.Add(new SyncResultDto(change.LocalId, change.ServerId, true, null));
                continue;
            }

            var title = change.Title?.Trim();
            if (string.IsNullOrWhiteSpace(title) || title.Length > 200)
            {
                return BadRequest("Task titles must be between 1 and 200 characters.");
            }

            if (change.Description?.Length > 4000)
            {
                return BadRequest("Task descriptions cannot exceed 4,000 characters.");
            }

            if (!Enum.TryParse<TaskPriority>(change.Priority, true, out var priority)
                || !Enum.IsDefined(priority))
            {
                return BadRequest("Task priority is invalid.");
            }

            if (change.SubjectId.HasValue
                && !await _context.Subjects.AnyAsync(subject => subject.SubjectId == change.SubjectId && subject.UserId == userId))
            {
                return BadRequest("The selected subject is not available to this user.");
            }

            if (task is null)
            {
                task = new StudyTask { UserId = userId };
                _context.StudyTasks.Add(task);
            }

            task.Title = title;
            task.Description = change.Description;
            task.DueDate = change.DueDate;
            task.Priority = priority;
            task.SubjectId = change.SubjectId;
            task.IsComplete = change.IsComplete;
            task.IsInbox = !change.SubjectId.HasValue;
            results.Add(new SyncResultDto(change.LocalId, change.ServerId, false, null, task));
        }

        await _context.SaveChangesAsync();

        return Ok(new
        {
            results = results.Select(result => new
            {
                localId = result.LocalId,
                serverId = result.Task?.StudyTaskId ?? result.ServerId,
                deleted = result.Deleted,
                conflict = result.Conflict
            })
        });
    }

    private bool TryGetUserId(out int userId)
    {
        return int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out userId);
    }

    public sealed class TaskSyncChange
    {
        public Guid LocalId { get; set; }
        public int? ServerId { get; set; }
        public bool Deleted { get; set; }
        public string? Title { get; set; }
        public string? Description { get; set; }
        public DateTimeOffset? DueDate { get; set; }
        public string? Priority { get; set; }
        public int? SubjectId { get; set; }
        public bool IsComplete { get; set; }
    }

    public sealed class SyncTaskDto
    {
        public int Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string? Description { get; set; }
        public DateTimeOffset? DueDate { get; set; }
        public string Priority { get; set; } = string.Empty;
        public int? SubjectId { get; set; }
        public bool IsComplete { get; set; }
        public bool IsInbox { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
    }

    private sealed record SyncResultDto(
        Guid LocalId,
        int? ServerId,
        bool Deleted,
        string? Conflict,
        StudyTask? Task = null);
}
