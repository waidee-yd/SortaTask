using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using SortaTask.Data;
using SortaTask.Models;
using SortaTask.Services;

namespace SortaTask.Controllers
{
    [Authorize]
    public class StudyNotesController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly INoteService _noteService;

        public StudyNotesController(ApplicationDbContext context, INoteService noteService)
        {
            _context = context;
            _noteService = noteService;
        }

        private async Task<User?> GetCurrentUserAsync()
        {
            var idValue = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(idValue, out var userId))
                return null;

            return await _context.Users.FirstOrDefaultAsync(user => user.Id == userId);
        }

        private async Task PopulateSubjectsDropDownAsync(int userId, int? selectedSubjectId = null)
        {
            var subjects = await _context.Subjects
                .Where(subject => subject.UserId == userId)
                .OrderBy(subject => subject.Name)
                .ToListAsync();

            ViewBag.Subjects = new SelectList(subjects, nameof(Subject.SubjectId), nameof(Subject.Name), selectedSubjectId);
        }

        public async Task<IActionResult> Index()
        {
            var user = await GetCurrentUserAsync();
            if (user == null)
                return RedirectToAction("Login", "Account");

            var notes = (await _context.StudyNotes
                .Include(note => note.Subject)
                .Where(note => note.UserId == user.Id)
                .ToListAsync())
                .OrderByDescending(note => note.UpdatedAt)
                .ThenBy(note => note.Title)
                .ToList();

            return View(notes);
        }

        public async Task<IActionResult> Create()
        {
            var user = await GetCurrentUserAsync();
            if (user == null)
                return RedirectToAction("Login", "Account");

            await PopulateSubjectsDropDownAsync(user.Id);
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create([Bind("Title,Contents,SubjectId")] StudyNote note)
        {
            var user = await GetCurrentUserAsync();
            if (user == null)
                return RedirectToAction("Login", "Account");

            ModelState.Remove(nameof(StudyNote.User));
            ModelState.Remove(nameof(StudyNote.Subject));

            if (Request.Form["SubjectId"] == "__new__")
            {
                ModelState.Remove(nameof(StudyNote.SubjectId));
                ModelState.AddModelError(
                    nameof(StudyNote.SubjectId),
                    "Click 'Save Subject' to finish creating the new subject, or pick an existing one.");
            }

            if (!ModelState.IsValid)
            {
                await PopulateSubjectsDropDownAsync(user.Id, note.SubjectId);
                return View(note);
            }

            var now = DateTimeOffset.UtcNow;
            note.CreatedAt = now;
            note.UpdatedAt = now;

            var result = await _noteService.CreateNoteAsync(user.Id, note);
            if (result.Status == NoteOperationStatus.InvalidSubject)
            {
                ModelState.AddModelError(nameof(note.SubjectId), result.ErrorMessage!);
                await PopulateSubjectsDropDownAsync(user.Id, note.SubjectId);
                return View(note);
            }

            return RedirectToAction(nameof(Index));
        }

        public async Task<IActionResult> Edit(int id)
        {
            var user = await GetCurrentUserAsync();
            if (user == null)
                return RedirectToAction("Login", "Account");

            var note = await _noteService.GetNoteForUserAsync(user.Id, id);
            if (note == null)
                return NotFound();

            await PopulateSubjectsDropDownAsync(user.Id, note.SubjectId);
            return View(note);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, [Bind("Title,Contents,SubjectId")] StudyNote input)
        {
            var user = await GetCurrentUserAsync();
            if (user == null)
                return RedirectToAction("Login", "Account");

            var note = await _noteService.GetNoteForUserAsync(user.Id, id);
            if (note == null)
                return NotFound();

            ModelState.Remove(nameof(StudyNote.User));
            ModelState.Remove(nameof(StudyNote.Subject));

            if (Request.Form["SubjectId"] == "__new__")
            {
                ModelState.Remove(nameof(StudyNote.SubjectId));
                ModelState.AddModelError(
                    nameof(StudyNote.SubjectId),
                    "Click 'Save Subject' to finish creating the new subject, or pick an existing one.");
            }

            if (!ModelState.IsValid)
            {
                note.Title = input.Title;
                note.Contents = input.Contents;
                note.SubjectId = input.SubjectId;
                await PopulateSubjectsDropDownAsync(user.Id, input.SubjectId);
                return View(note);
            }

            var result = await _noteService.UpdateNoteAsync(user.Id, id, input);
            if (result.Status == NoteOperationStatus.NotFound)
                return NotFound();

            if (result.Status == NoteOperationStatus.InvalidSubject)
            {
                ModelState.AddModelError(nameof(input.SubjectId), result.ErrorMessage!);
                note.Title = input.Title;
                note.Contents = input.Contents;
                note.SubjectId = input.SubjectId;
                await PopulateSubjectsDropDownAsync(user.Id, input.SubjectId);
                return View(note);
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(int id)
        {
            var user = await GetCurrentUserAsync();
            if (user == null)
                return RedirectToAction("Login", "Account");

            var deleted = await _noteService.DeleteNoteAsync(user.Id, id);
            if (!deleted)
                return NotFound();

            return RedirectToAction(nameof(Index));
        }
    }
}