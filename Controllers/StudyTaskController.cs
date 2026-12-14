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
    public class StudyTaskController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly ITaskService _taskService;

        public StudyTaskController(ApplicationDbContext context, ITaskService taskService)
        {
            _context = context;
            _taskService = taskService;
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

            var tasks = await _taskService.GetTasksForUserAsync(user.Id);
            return View(tasks);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleComplete(int id)
        {
            var user = await GetCurrentUserAsync();

            if (user == null)
            {
                return RedirectToAction("Login", "Account");
            }

            var task = await _context.StudyTasks
                .FirstOrDefaultAsync(task => task.StudyTaskId == id && task.UserId == user.Id);

            if (task == null)
            {
                return NotFound();
            }

            task.IsComplete = !task.IsComplete;
            await _context.SaveChangesAsync();

            return RedirectToAction(nameof(Index));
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
        public async Task<IActionResult> Create([Bind("Title,Description,DueDate,Priority,SubjectId")] StudyTask task)
        {
            var user = await GetCurrentUserAsync();
            if (user == null)
                return RedirectToAction("Login", "Account");

            if (!ModelState.IsValid)
                return View(task);

            var result = await _taskService.CreateTaskAsync(user.Id, task);
            if (result.Status == TaskOperationStatus.InvalidSubject)
            {
                ModelState.AddModelError(nameof(task.SubjectId), result.ErrorMessage!);
                return View(task);
            }

            return RedirectToAction(nameof(Index));
        }

        public async Task<IActionResult> Edit(int id)
        {
            var user = await GetCurrentUserAsync();
            if (user == null)
                return RedirectToAction("Login", "Account");

            var task = await _taskService.GetTaskForUserAsync(user.Id, id);
            if (task == null)
                return NotFound();

            return View(task);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, [Bind("Title,Description,DueDate,Priority,SubjectId")] StudyTask input)
        {
            var user = await GetCurrentUserAsync();
            if (user == null)
                return RedirectToAction("Login", "Account");

            var task = await _taskService.GetTaskForUserAsync(user.Id, id);
            if (task == null)
                return NotFound();

            if (!ModelState.IsValid)
                return View(task);

            var result = await _taskService.UpdateTaskAsync(user.Id, id, input);
            if (result.Status == TaskOperationStatus.NotFound)
                return NotFound();

            if (result.Status == TaskOperationStatus.InvalidSubject)
            {
                ModelState.AddModelError(nameof(input.SubjectId), result.ErrorMessage!);
                return View(task);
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

            var deleted = await _taskService.DeleteTaskAsync(user.Id, id);
            if (!deleted)
                return NotFound();

            return RedirectToAction(nameof(Index));
        }
    }
}