using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SortaTask.Data;
using SortaTask.Models;
using Microsoft.AspNetCore.Authorization;

namespace SortaTask.Controllers
{
    [Authorize]
    public class StudyNotesController : Controller
    {
        private readonly ApplicationDbContext _context;

        public StudyNotesController(ApplicationDbContext context)
        {
            _context = context;
        }

        private async Task<User?> GetCurrentUserAsync()
        {
            var username = HttpContext.Session.GetString("Username");

            if (string.IsNullOrEmpty(username))
            {
                return null;
            }

            return await _context.Users.FirstOrDefaultAsync(user => user.Username == username);
        }

        public async Task<IActionResult> Index()
        {
            var user = await GetCurrentUserAsync();

            if (user == null)
            {
                return RedirectToAction("Login", "Account");
            }

            var notes = await _context.StudyNotes.Where(note => note.UserId == user.Id).OrderBy(note => note.Title).ToListAsync();

            return View(notes);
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
        public async Task<IActionResult> Create([Bind("Title,Contents,SubjectId")] StudyNote note)
        {
            var user = await GetCurrentUserAsync();

            if (user == null)
            {
                return RedirectToAction("Login", "Account");
            }

            if (note.SubjectId.HasValue)
            {
                var ownsSubject = await _context.Subjects.AnyAsync(subject => subject.SubjectId == note.SubjectId.Value && subject.UserId == user.Id);

                if (!ownsSubject)
                {
                    ModelState.AddModelError(
                        nameof(note.SubjectId),
                        "Choose one of your own subjects.");
                }
            }

            if (!ModelState.IsValid)
            {
                return View(note);
            }

            note.UserId = user.Id;
            _context.StudyNotes.Add(note);
            await _context.SaveChangesAsync();

            return RedirectToAction(nameof(Index));
        }

        public async Task<IActionResult> Edit(int id)
        {

            var user = await GetCurrentUserAsync();

            if (user == null)
            {
                return RedirectToAction("Login", "Account");
            }

            var note = await _context.StudyNotes.FirstOrDefaultAsync(note => note.StudyNoteId == id && note.UserId == user.Id);

            if (note == null)
            {
                return NotFound();
            }

            return View(note);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, [Bind("Title,Contents,SubjectId")] StudyNote input)
        {
            var user = await GetCurrentUserAsync();

            if (user == null)
            {
                return RedirectToAction("Login", "Account");
            }

            var note = await _context.StudyNotes.FirstOrDefaultAsync(note => note.StudyNoteId == id && note.UserId == user.Id);

            if (note == null)
            {
                return NotFound();
            }

            if (input.SubjectId.HasValue)
            {
                var ownsSubject = await _context.Subjects.AnyAsync(subject => subject.SubjectId == input.SubjectId.Value && subject.UserId == user.Id);

                if (!ownsSubject)
                {
                    ModelState.AddModelError(nameof(input.SubjectId), "Choose one of your own subjects.");
                }
            }

            if (!ModelState.IsValid)
            {
                return View(note);
            }

            note.Title = input.Title;
            note.Contents = input.Contents;
            note.SubjectId = input.SubjectId;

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

            var note = await _context.StudyNotes.FirstOrDefaultAsync(note => note.StudyNoteId == id && note.UserId == user.Id);

            if (note == null)
            {
                return NotFound();
            }

            _context.StudyNotes.Remove(note);
            await _context.SaveChangesAsync();

            return RedirectToAction(nameof(Index));
        }
    }
}
