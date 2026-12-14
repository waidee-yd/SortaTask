using Microsoft.AspNetCore.Mvc;
using SortaTask.Models;
using SortaTask.Services;
using System.Security.Claims;

namespace SortaTask.Controllers
{
    public class SubjectController : Controller
    {
        private readonly ApplicationDbContext _context;

        public SubjectController(ApplicationDbContext context)
        {
            _subjectService = subjectService;
        }

        private bool TryGetUserId(out int userId)
        {
            var idValue = User.FindFirstValue(ClaimTypes.NameIdentifier);
            return int.TryParse(idValue, out userId);
        }

        public async Task<IActionResult> Index()
        {
            var user = await GetCurrentUserAsync();

            if (user == null)
            {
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
            if (!TryGetUserId(out var userId))
                return RedirectToAction("Login", "Account");

            // User navigation property is assigned server-side after validation
            ModelState.Remove(nameof(Subject.User));

            subject.Name = subject.Name?.Trim() ?? string.Empty;
            subject.ColorTag = string.IsNullOrWhiteSpace(subject.ColorTag)
                ? "#1e563a"
                : subject.ColorTag.Trim();

            if (!string.IsNullOrEmpty(subject.Name))
            {
                var duplicateExists = await _context.Subjects
                    .AnyAsync(s => s.UserId == user.Id && s.Name.ToLower() == subject.Name.ToLower());

                if (duplicateExists)
                {
                    ModelState.AddModelError(nameof(Subject.Name), "You already have a subject with this name.");
                }
            }

            subject.Name = trimmedName;
            subject.ColorTag = trimmedColor;

            if (!ModelState.IsValid)
            {
                return View(subject);
            }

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