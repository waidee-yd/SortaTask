using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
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

        public async Task<IActionResult> Index()
        {
            var user = await GetCurrentUserAsync();
            if (user == null)
                return RedirectToAction("Login", "Account");

            var notes = await _noteService.GetNotesForUserAsync(user.Id);
            return View(notes);
        }

        public async Task<IActionResult> Create()
        {
            var user = await GetCurrentUserAsync();
            if (user == null)
                return RedirectToAction("Login", "Account");

            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create([Bind("Title,Contents,SubjectId")] StudyNote note)
        {
            var user = await GetCurrentUserAsync();
            if (user == null)
                return RedirectToAction("Login", "Account");

            if (!ModelState.IsValid)
                return View(note);

            var result = await _noteService.CreateNoteAsync(user.Id, note);
            if (result.Status == NoteOperationStatus.InvalidSubject)
            {
                ModelState.AddModelError(nameof(note.SubjectId), result.ErrorMessage!);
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

            if (!ModelState.IsValid)
                return View(note);

            var result = await _noteService.UpdateNoteAsync(user.Id, id, input);
            if (result.Status == NoteOperationStatus.NotFound)
                return NotFound();

            if (result.Status == NoteOperationStatus.InvalidSubject)
            {
                ModelState.AddModelError(nameof(input.SubjectId), result.ErrorMessage!);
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