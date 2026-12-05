using Microsoft.AspNetCore.Mvc;
using SortaTask.Models;
using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using SortaTask.Data;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;

namespace SortaTask.Controllers
{
    [Authorize]
    public class HomeController : Controller
    {
        private readonly ApplicationDbContext _context;

        public HomeController(ApplicationDbContext context)
        {
            _context = context;
        }

        public IActionResult Index()
        {
            return View();
        }

        public IActionResult Privacy()
        {
            return View();
        }

        public async Task<IActionResult> Dashboard()
        {
            var username = User.Identity?.Name ?? HttpContext.Session.GetString("Username") ?? "Student";
            ViewBag.Username = username;

            var idValue = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (int.TryParse(idValue, out var userId))
            {
                ViewBag.Subjects = await _context.Subjects
                    .Where(s => s.UserId == userId)
                    .ToListAsync();
            }
            else
            {
                ViewBag.Subjects = new List<Subject>();
            }

            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> QuickAdd(string itemType, string title, int? subjectId)
        {
            var idValue = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(idValue, out var userId))
            {
                return RedirectToAction("Login", "Account");
            }

            if (string.IsNullOrWhiteSpace(title))
            {
                return RedirectToAction(nameof(Dashboard));
            }

            var cleanTitle = title.Trim();

            if (string.Equals(itemType, "Note", StringComparison.OrdinalIgnoreCase))
            {
                _context.StudyNotes.Add(new StudyNote
                {
                    UserId = userId,
                    Title = cleanTitle,
                    Contents = cleanTitle,
                    SubjectId = subjectId,
                    CreatedAt = DateTimeOffset.UtcNow,
                    UpdatedAt = DateTimeOffset.UtcNow
                });
            }
            else
            {
                _context.StudyTasks.Add(new StudyTask
                {
                    UserId = userId,
                    Title = cleanTitle,
                    SubjectId = subjectId,
                    IsInbox = subjectId == null,
                    CreatedAt = DateTimeOffset.UtcNow
                });
            }

            await _context.SaveChangesAsync();
            return RedirectToAction(nameof(Dashboard));
        }

        public async Task<IActionResult> Inbox()
        {
            var idValue = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(idValue, out var userId))
            {
                return RedirectToAction("Login", "Account");
            }

            var inboxTasks = await _context.StudyTasks
                .Where(t => t.UserId == userId && (t.SubjectId == null || t.IsInbox))
                .OrderByDescending(t => t.CreatedAt)
                .ToListAsync();

            var inboxNotes = await _context.StudyNotes
                .Where(n => n.UserId == userId && n.SubjectId == null)
                .OrderByDescending(n => n.CreatedAt)
                .ToListAsync();

            ViewBag.InboxTasks = inboxTasks;
            ViewBag.InboxNotes = inboxNotes;
            ViewBag.Subjects = await _context.Subjects
                .Where(s => s.UserId == userId)
                .OrderBy(s => s.Name)
                .ToListAsync();

            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AssignSubject(string itemType, int itemId, int subjectId)
        {
            var idValue = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(idValue, out var userId))
            {
                return RedirectToAction("Login", "Account");
            }

            var ownsSubject = await _context.Subjects
                .AnyAsync(s => s.SubjectId == subjectId && s.UserId == userId);
            if (!ownsSubject)
            {
                return RedirectToAction(nameof(Inbox));
            }

            if (string.Equals(itemType, "Note", StringComparison.OrdinalIgnoreCase))
            {
                var note = await _context.StudyNotes
                    .FirstOrDefaultAsync(n => n.StudyNoteId == itemId && n.UserId == userId);
                if (note != null)
                {
                    note.SubjectId = subjectId;
                    note.UpdatedAt = DateTimeOffset.UtcNow;
                    await _context.SaveChangesAsync();
                }
            }
            else
            {
                var task = await _context.StudyTasks
                    .FirstOrDefaultAsync(t => t.StudyTaskId == itemId && t.UserId == userId);
                if (task != null)
                {
                    task.SubjectId = subjectId;
                    task.IsInbox = false;
                    await _context.SaveChangesAsync();
                }
            }

            return RedirectToAction(nameof(Inbox));
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        [AllowAnonymous]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}