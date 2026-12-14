using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SortaTask.Models;
using SortaTask.Services;
using System.Diagnostics;
using System.Security.Claims;

namespace SortaTask.Controllers
{
    [Authorize]
    public class HomeController : Controller
    {
        private readonly IHomeService _homeService;

        public HomeController(IHomeService homeService)
        {
            _homeService = homeService;
        }

        public IActionResult Index() => View();

        public IActionResult Privacy() => View();

        public async Task<IActionResult> Dashboard()
        {
            if (!TryGetUserId(out var userId))
                return RedirectToAction("Login", "Account");

            var contentCounts = await _homeService.GetContentCountsForUserAsync(userId);
            var model = new DashboardViewModel
            {
                Username = User.Identity?.Name ?? HttpContext.Session.GetString("Username") ?? "Student",
                TaskCount = contentCounts.TaskCount,
                NoteCount = contentCounts.NoteCount,
                Subjects = await _homeService.GetDashboardSubjectsAsync(userId)
            };

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> QuickAdd(string itemType, string title, int? subjectId)
        {
            if (!TryGetUserId(out var userId))
                return RedirectToAction("Login", "Account");

            var added = await _homeService.QuickAddAsync(userId, itemType, title, subjectId);
            if (!added)
                TempData["QuickAddError"] = "Add a title and choose a valid item type and subject.";

            return RedirectToAction(nameof(Dashboard));
        }

        public async Task<IActionResult> Inbox()
        {
            if (!TryGetUserId(out var userId))
                return RedirectToAction("Login", "Account");

            var data = await _homeService.GetInboxDataAsync(userId);
            ViewBag.InboxTasks = data.Tasks;
            ViewBag.InboxNotes = data.Notes;
            ViewBag.Subjects = data.Subjects;

            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AssignSubject(string itemType, int itemId, int subjectId)
        {
            if (!TryGetUserId(out var userId))
                return RedirectToAction("Login", "Account");

            await _homeService.AssignSubjectAsync(userId, itemType, itemId, subjectId);
            return RedirectToAction(nameof(Inbox));
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        [AllowAnonymous]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }

        private bool TryGetUserId(out int userId)
        {
            var idValue = User.FindFirstValue(ClaimTypes.NameIdentifier);
            return int.TryParse(idValue, out userId);
        }
    }
}