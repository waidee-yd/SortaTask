using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SortaTask.Models;
using SortaTask.Services;
using System.Security.Claims;

namespace SortaTask.Controllers
{
    [Authorize]
    public class SubjectController : Controller
    {
        private readonly ISubjectService _subjectService;

        public SubjectController(ISubjectService subjectService)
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
            if (!TryGetUserId(out var userId))
                return RedirectToAction("Login", "Account");

            var subjects = await _subjectService.GetSubjectsForUserAsync(userId);
            return View(subjects);
        }

        public IActionResult Create()
        {
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create([Bind("Name,ColorTag")] Subject subject)
        {
            if (!TryGetUserId(out var userId))
                return RedirectToAction("Login", "Account");

            if (!ModelState.IsValid)
                return View(subject);

            await _subjectService.CreateSubjectAsync(userId, subject);
            return RedirectToAction(nameof(Index));
        }
    }
}