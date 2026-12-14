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
            ViewBag.Username = User.Identity?.Name ?? HttpContext.Session.GetString("Username") ?? "Student";

            ViewBag.Subjects = TryGetUserId(out var userId)
                ? await _homeService.GetSubjectsForUserAsync(userId)
                : new List<Subject>();

            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> QuickAdd(string itemType, string title, int? subjectId)
        {
            if (!TryGetUserId(out var userId))
                return RedirectToAction("Login", "Account");

            await _homeService.QuickAddAsync(userId, itemType, title, subjectId);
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