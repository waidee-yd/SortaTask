using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SortaTask.Data;
using SortaTask.Models;
using System.Security.Claims;

namespace SortaTask.Controllers
{
    public class SubjectController : Controller
    {
        private readonly ApplicationDbContext _context;

        public SubjectController(ApplicationDbContext context)
        {
            _context = context;
        }

        private async Task<User?> GetCurrentUserAsync()
        {
            var idValue = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(idValue, out var userId))
                return null;

            return await _context.Users.FirstOrDefaultAsync(user => user.Id == userId);
        }

        public async Task<IActionResult> Index()
        {
            var user = await GetCurrentUserAsync();
            if (user == null)
                return RedirectToAction("Login", "Account");

            var subjects = await _context.Subjects
                .Where(subject => subject.UserId == user.Id)
                .OrderBy(subject => subject.Name)
                .ToListAsync();

            return View(subjects);
        }

        public async Task<IActionResult> Create()
        {
            var user = await GetCurrentUserAsync();

            if (user == null)
            {
                return RedirectToAction("Login", "Account");
            }

            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create([Bind("Name,ColorTag")] Subject subject)
        {
            var user = await GetCurrentUserAsync();
            if (user == null)
                return RedirectToAction("Login", "Account");

            ModelState.Remove(nameof(Subject.User));
            ModelState.Remove(nameof(Subject.UserId));

            subject.Name = subject.Name?.Trim() ?? string.Empty;
            subject.ColorTag = string.IsNullOrWhiteSpace(subject.ColorTag)
                ? "#1e563a"
                : subject.ColorTag.Trim();

            if (!string.IsNullOrEmpty(subject.Name))
            {
                var duplicateExists = await _context.Subjects
                    .AnyAsync(existing => existing.UserId == user.Id
                                       && existing.Name.ToLower() == subject.Name.ToLower());

                if (duplicateExists)
                    ModelState.AddModelError(nameof(Subject.Name), "You already have a subject with this name.");
            }

            if (!ModelState.IsValid)
                return View(subject);

            subject.UserId = user.Id;
            _context.Subjects.Add(subject);
            await _context.SaveChangesAsync();

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateInline([FromForm] string name, [FromForm] string? colorTag)
        {
            var user = await GetCurrentUserAsync();

            if (user == null)
            {
                return Unauthorized();
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                return BadRequest(new { message = "Course name is required." });
            }

            var trimmedName = name.Trim();
            if (trimmedName.Length > 100)
            {
                return BadRequest(new { message = "Course name must be 100 characters or fewer." });
            }

            var trimmedColor = string.IsNullOrWhiteSpace(colorTag) ? "#1e563a" : colorTag.Trim();
            if (trimmedColor.Length > 32)
            {
                return BadRequest(new { message = "Color tag must be 32 characters or fewer." });
            }

            var existingSubject = await _context.Subjects
                .FirstOrDefaultAsync(s => s.UserId == user.Id && s.Name.ToLower() == trimmedName.ToLower());

            if (existingSubject != null)
            {
                return BadRequest(new { message = $"\"{existingSubject.Name}\" already exists in your subjects." });
            }

            var subject = new Subject
            {
                UserId = user.Id,
                Name = trimmedName,
                ColorTag = trimmedColor
            };

            _context.Subjects.Add(subject);
            await _context.SaveChangesAsync();

            return Ok(new
            {
                subjectId = subject.SubjectId,
                name = subject.Name,
                colorTag = subject.ColorTag
            });
        }

        public async Task<IActionResult> Details(int id)
        {
            var user = await GetCurrentUserAsync();
            if (user == null)
                return RedirectToAction("Login", "Account");

            var subject = await _context.Subjects
                .FirstOrDefaultAsync(item => item.SubjectId == id && item.UserId == user.Id);
            if (subject == null)
                return NotFound();

            var tasks = await _context.StudyTasks
                .Where(task => task.UserId == user.Id && task.SubjectId == id)
                .OrderBy(task => task.IsComplete)
                .ThenBy(task => task.DueDate)
                .ThenBy(task => task.Title)
                .ToListAsync();
            var notes = await _context.StudyNotes
                .Where(note => note.UserId == user.Id && note.SubjectId == id)
                .OrderByDescending(note => note.UpdatedAt)
                .ToListAsync();

            return View(new SubjectWorkspaceViewModel
            {
                Subject = subject,
                Tasks = tasks,
                Notes = notes
            });
        }

        public async Task<IActionResult> Edit(int id)
        {
            var user = await GetCurrentUserAsync();

            if (user == null)
            {
                return RedirectToAction("Login", "Account");
            }

            var subject = await _context.Subjects
                .FirstOrDefaultAsync(s => s.SubjectId == id && s.UserId == user.Id);

            if (subject == null)
            {
                return NotFound();
            }

            return View(subject);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, [Bind("Name,ColorTag")] Subject input)
        {
            var user = await GetCurrentUserAsync();

            if (user == null)
            {
                return RedirectToAction("Login", "Account");
            }

            var subject = await _context.Subjects
                .FirstOrDefaultAsync(s => s.SubjectId == id && s.UserId == user.Id);

            if (subject == null)
            {
                return NotFound();
            }

            ModelState.Remove(nameof(Subject.User));

            var trimmedName = input.Name?.Trim() ?? string.Empty;
            var trimmedColor = string.IsNullOrWhiteSpace(input.ColorTag)
                ? "#1e563a"
                : input.ColorTag.Trim();

            if (!string.IsNullOrEmpty(trimmedName))
            {
                var duplicateExists = await _context.Subjects
                    .AnyAsync(s => s.UserId == user.Id
                                && s.SubjectId != id
                                && s.Name.ToLower() == trimmedName.ToLower());

                if (duplicateExists)
                {
                    ModelState.AddModelError(nameof(Subject.Name), "You already have another subject with this name.");
                }
            }

            subject.Name = trimmedName;
            subject.ColorTag = trimmedColor;

            if (!ModelState.IsValid)
            {
                return View(subject);
            }

            await _context.SaveChangesAsync();
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(int id)
        {
            var user = await GetCurrentUserAsync();

            if (user == null)
            {
                return RedirectToAction("Login", "Account");
            }

            var subject = await _context.Subjects
                .FirstOrDefaultAsync(s => s.SubjectId == id && s.UserId == user.Id);

            if (subject == null)
            {
                return NotFound();
            }

            _context.Subjects.Remove(subject);
            await _context.SaveChangesAsync();

            return RedirectToAction(nameof(Index));
        }
    }
}